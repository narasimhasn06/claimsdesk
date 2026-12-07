using System.Security.Cryptography;
using ClaimsDesk.Notifications.Api.Data;
using ClaimsDesk.Notifications.Api.Sms;
using ClaimsDesk.Shared.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;

public sealed class FactIfDbAttribute : FactAttribute
{
    public FactIfDbAttribute()
    {
        if (Environment.GetEnvironmentVariable("TEST_DB") is null) Skip = "Set TEST_DB to run the database tests.";
    }
}

public sealed class MessagingDb : IAsyncLifetime
{
    public static readonly FieldCipher Cipher =
        FieldCipher.Create(RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(32));
    private DbContextOptions<NotificationsDb>? _options;

    public NotificationsDb Open() => new(_options!, Cipher);

    public async Task InitializeAsync()
    {
        var cs = Environment.GetEnvironmentVariable("TEST_DB");
        if (cs is null) return;
        var b = new NpgsqlConnectionStringBuilder(cs);
        b.Database += "_msg";                        // its own database, so other test projects are not disturbed
        _options = new DbContextOptionsBuilder<NotificationsDb>().UseNpgsql(b.ConnectionString).Options;
        await using var db = Open();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;
}

public class MessageServiceTests(MessagingDb fx) : IClassFixture<MessagingDb>
{
    private sealed class FakeChannel(SendResult result) : IMessageChannel
    {
        public int Calls;
        public string Name => "sms";
        public Task<SendResult> SendAsync(string toPhone, string text, string statusCallbackUrl, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(result);
        }
    }

    private static readonly SendResult Sent = new(true, "SMfake", null);

    private static async Task<int> AddContact(NotificationsDb db, bool optedOut = false)
    {
        var id = Random.Shared.Next(1000, int.MaxValue);
        const string phone = "+919876543210";
        db.Contacts.Add(new PatientContact
        {
            PatientId = id, Phone = phone, PhoneHash = MessagingDb.Cipher.Hash(phone),
            Channel = "sms", OptedOut = optedOut, UpdatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return id;
    }

    private static MessageService Service(NotificationsDb db, FakeChannel ch) =>
        new(db, [ch], Options.Create(new TwilioOptions { PublicBaseUrl = "http://localhost:8080" }),
            TimeProvider.System, NullLogger<MessageService>.Instance);

    private static ClaimEvent Event(int patientId, string key, string status = "Paid") =>
        new(1, "CLM-2026-0042", patientId, status, 45m, key);

    [FactIfDb]
    public async Task Paid_claim_sends_once()
    {
        await using var db = fx.Open();
        var patient = await AddContact(db);
        var ch = new FakeChannel(Sent);
        var key = Guid.NewGuid().ToString();

        await Service(db, ch).HandleClaimEventAsync(Event(patient, key), default);

        Assert.Equal(1, ch.Calls);
        await using var check = fx.Open();
        var row = await check.Messages.SingleAsync(m => m.EventKey == key);
        Assert.Equal("sent", row.Status);
        Assert.Equal("SMfake", row.ProviderId);
    }

    [FactIfDb]
    public async Task The_same_event_twice_sends_once()
    {
        await using var db = fx.Open();
        var patient = await AddContact(db);
        var ch = new FakeChannel(Sent);
        var key = Guid.NewGuid().ToString();

        await Service(db, ch).HandleClaimEventAsync(Event(patient, key), default);
        await using var second = fx.Open();
        await Service(second, ch).HandleClaimEventAsync(Event(patient, key), default);

        Assert.Equal(1, ch.Calls);
        await using var check = fx.Open();
        Assert.Equal(1, await check.Messages.CountAsync(m => m.EventKey == key));
    }

    [FactIfDb]
    public async Task Opted_out_contact_is_skipped_and_never_texted()
    {
        await using var db = fx.Open();
        var patient = await AddContact(db, optedOut: true);
        var ch = new FakeChannel(Sent);
        var key = Guid.NewGuid().ToString();

        await Service(db, ch).HandleClaimEventAsync(Event(patient, key), default);

        Assert.Equal(0, ch.Calls);
        await using var check = fx.Open();
        var row = await check.Messages.SingleAsync(m => m.EventKey == key);
        Assert.Equal("skipped", row.Status);
        Assert.Equal("opted-out", row.ErrorCode);
    }

    [FactIfDb]
    public async Task Patient_with_no_contact_is_skipped()
    {
        await using var db = fx.Open();
        var ch = new FakeChannel(Sent);
        var key = Guid.NewGuid().ToString();

        await Service(db, ch).HandleClaimEventAsync(Event(Random.Shared.Next(1000, int.MaxValue), key), default);

        Assert.Equal(0, ch.Calls);
        await using var check = fx.Open();
        var row = await check.Messages.SingleAsync(m => m.EventKey == key);
        Assert.Equal("skipped", row.Status);
        Assert.Equal("no-contact", row.ErrorCode);
    }

    [FactIfDb]
    public async Task A_failing_channel_stores_failed_with_the_code()
    {
        await using var db = fx.Open();
        var patient = await AddContact(db);
        var ch = new FakeChannel(new SendResult(false, null, "21211"));
        var key = Guid.NewGuid().ToString();

        await Service(db, ch).HandleClaimEventAsync(Event(patient, key), default);

        await using var check = fx.Open();
        var row = await check.Messages.SingleAsync(m => m.EventKey == key);
        Assert.Equal("failed", row.Status);
        Assert.Equal("21211", row.ErrorCode);
    }

    [FactIfDb]
    public async Task Other_statuses_send_nothing_and_store_nothing()
    {
        await using var db = fx.Open();
        var patient = await AddContact(db);
        var ch = new FakeChannel(Sent);
        var key = Guid.NewGuid().ToString();

        await Service(db, ch).HandleClaimEventAsync(Event(patient, key, "InReview"), default);

        Assert.Equal(0, ch.Calls);
        await using var check = fx.Open();
        Assert.Equal(0, await check.Messages.CountAsync(m => m.EventKey == key));
    }
}