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
    private sealed class FakeChannel(SendResult result, string name = "sms") : IMessageChannel
    {
        public int Calls;
        public string Name => name;
        public Task<SendResult> SendAsync(string toPhone, string text, string statusCallbackUrl, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(result);
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static readonly SendResult Sent = new(true, "SMfake", null);
    private static readonly DateTimeOffset Night = new(2026, 12, 7, 22, 0, 0, TimeSpan.Zero);          // 22:00 UTC
    private static readonly DateTimeOffset NextMorning = new(2026, 12, 8, 8, 1, 0, TimeSpan.Zero);     // just after a 08:00 UTC window end
    private static readonly DateTime? Release = new DateTime(2026, 12, 8, 8, 0, 0, DateTimeKind.Utc);

    private static async Task<int> AddContact(NotificationsDb db, bool optedOut = false, string channel = "sms",
        int? quietStart = null, int? quietEnd = null, string zone = "UTC")
    {
        var id = Random.Shared.Next(1000, int.MaxValue);
        const string phone = "+919876543210";
        db.Contacts.Add(new PatientContact
        {
            PatientId = id, Phone = phone, PhoneHash = MessagingDb.Cipher.Hash(phone),
            Channel = channel, OptedOut = optedOut, UpdatedAt = DateTime.UtcNow,
            QuietStartHour = quietStart, QuietEndHour = quietEnd, TimeZone = zone
        });
        await db.SaveChangesAsync();
        return id;
    }

    private static MessageService ServiceAt(TimeProvider time, NotificationsDb db, params IMessageChannel[] channels) =>
        new(db, channels, Options.Create(new TwilioOptions { PublicBaseUrl = "http://localhost:8080" }),
            time, NullLogger<MessageService>.Instance);

    private static MessageService Service(NotificationsDb db, params IMessageChannel[] channels) =>
        ServiceAt(TimeProvider.System, db, channels);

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

    // ---- Day 9 ----

    [FactIfDb]
    public async Task A_whatsapp_patient_gets_whatsapp_and_not_sms()
    {
        await using var db = fx.Open();
        var patient = await AddContact(db, channel: "whatsapp");
        var sms = new FakeChannel(Sent);
        var wa = new FakeChannel(new SendResult(true, "SMwa", null), "whatsapp");
        var key = Guid.NewGuid().ToString();

        await Service(db, sms, wa).HandleClaimEventAsync(Event(patient, key), default);

        Assert.Equal(0, sms.Calls);
        Assert.Equal(1, wa.Calls);
        await using var check = fx.Open();
        var row = await check.Messages.SingleAsync(m => m.EventKey == key);
        Assert.Equal("whatsapp", row.Channel);
        Assert.Equal("SMwa", row.ProviderId);
    }

    [FactIfDb]
    public async Task Quiet_hours_defer_the_message_and_keep_its_text()
    {
        await using var db = fx.Open();
        var patient = await AddContact(db, quietStart: 21, quietEnd: 8);
        var ch = new FakeChannel(Sent);
        var key = Guid.NewGuid().ToString();

        await ServiceAt(new FixedTime(Night), db, ch).HandleClaimEventAsync(Event(patient, key), default);

        Assert.Equal(0, ch.Calls);
        await using var check = fx.Open();
        var row = await check.Messages.SingleAsync(m => m.EventKey == key);
        Assert.Equal("deferred", row.Status);
        Assert.Equal(Release, row.SendAfter);
        Assert.Contains("ending 0042", row.Body);
    }

    [FactIfDb]
    public async Task A_deferred_message_waits_while_the_window_is_open()
    {
        await using var db = fx.Open();
        var patient = await AddContact(db, quietStart: 21, quietEnd: 8);
        var ch = new FakeChannel(Sent);
        var key = Guid.NewGuid().ToString();
        await ServiceAt(new FixedTime(Night), db, ch).HandleClaimEventAsync(Event(patient, key), default);

        await using var later = fx.Open();
        await ServiceAt(new FixedTime(Night.AddHours(1)), later, ch).SendDueAsync(default);

        Assert.Equal(0, ch.Calls);
        await using var check = fx.Open();
        Assert.Equal("deferred", (await check.Messages.SingleAsync(m => m.EventKey == key)).Status);
    }

    [FactIfDb]
    public async Task A_deferred_message_is_sent_when_the_window_ends()
    {
        await using var db = fx.Open();
        var patient = await AddContact(db, quietStart: 21, quietEnd: 8);
        var ch = new FakeChannel(Sent);
        var key = Guid.NewGuid().ToString();
        await ServiceAt(new FixedTime(Night), db, ch).HandleClaimEventAsync(Event(patient, key), default);

        await using var later = fx.Open();
        await ServiceAt(new FixedTime(NextMorning), later, ch).SendDueAsync(default);

        Assert.True(ch.Calls >= 1);      // other tests may have left deferred rows that are also due
        await using var check = fx.Open();
        var row = await check.Messages.SingleAsync(m => m.EventKey == key);
        Assert.Equal("sent", row.Status);
        Assert.Null(row.Body);           // the text is dropped once it has gone
        Assert.Null(row.SendAfter);
    }

    [FactIfDb]
    public async Task A_patient_who_opts_out_while_waiting_gets_nothing()
    {
        await using var db = fx.Open();
        var patient = await AddContact(db, quietStart: 21, quietEnd: 8);
        var ch = new FakeChannel(Sent);
        var key = Guid.NewGuid().ToString();
        await ServiceAt(new FixedTime(Night), db, ch).HandleClaimEventAsync(Event(patient, key), default);

        await using var edit = fx.Open();
        var contact = await edit.Contacts.SingleAsync(c => c.PatientId == patient);
        contact.OptedOut = true;
        await edit.SaveChangesAsync();

        await using var later = fx.Open();
        await ServiceAt(new FixedTime(NextMorning), later, ch).SendDueAsync(default);

        await using var check = fx.Open();
        var row = await check.Messages.SingleAsync(m => m.EventKey == key);
        Assert.Equal("skipped", row.Status);
        Assert.Equal("opted-out", row.ErrorCode);
        Assert.Null(row.Body);
    }

    [FactIfDb]
    public async Task Quiet_hours_use_the_patients_time_zone()
    {
        await using var db = fx.Open();
        // 22:00 UTC is 17:00 in New York, so a 21-to-8 window there is closed and the message goes out at once.
        var patient = await AddContact(db, quietStart: 21, quietEnd: 8, zone: "America/New_York");
        var ch = new FakeChannel(Sent);
        var key = Guid.NewGuid().ToString();

        await ServiceAt(new FixedTime(Night), db, ch).HandleClaimEventAsync(Event(patient, key), default);

        Assert.Equal(1, ch.Calls);
        await using var check = fx.Open();
        Assert.Equal("sent", (await check.Messages.SingleAsync(m => m.EventKey == key)).Status);
    }
}