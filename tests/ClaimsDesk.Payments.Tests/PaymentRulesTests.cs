using ClaimsDesk.Payments.Api;
using ClaimsDesk.Payments.Api.Clients;
using ClaimsDesk.Payments.Api.Data;
using ClaimsDesk.Payments.Api.Razorpay;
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

public sealed class PaymentsTestDb : IAsyncLifetime
{
    private DbContextOptions<PaymentsDb>? _options;

    public PaymentsDb Open() => new(_options!);

    public async Task InitializeAsync()
    {
        var cs = Environment.GetEnvironmentVariable("TEST_DB");
        if (cs is null) return;
        var b = new NpgsqlConnectionStringBuilder(cs);
        b.Database += "_pay";                        // its own database, like the Notifications tests do with _msg
        _options = new DbContextOptionsBuilder<PaymentsDb>().UseNpgsql(b.ConnectionString).Options;
        await using var db = Open();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;
}

public class PaymentServiceTests(PaymentsTestDb fx) : IClassFixture<PaymentsTestDb>
{
    private sealed class FakeClaims : IClaimsClient
    {
        public ClaimBalance? Balance;
        public bool Accept = true;
        public readonly List<ApplyPayment> Applied = [];
        public Task<ClaimBalance?> GetBalanceAsync(int claimId, CancellationToken ct) => Task.FromResult(Balance);
        public Task<bool> ApplyPaymentAsync(ApplyPayment payment, CancellationToken ct)
        {
            Applied.Add(payment);
            return Task.FromResult(Accept);
        }
        public readonly List<ClaimsPaymentRow> Ledger = [];
        public Task<List<ClaimsPaymentRow>> ListPatientPaymentsAsync(CancellationToken ct) => Task.FromResult(Ledger.ToList());
    }

    private sealed class FakeRazorpay : IRazorpayLinks
    {
        public readonly string LinkId = "plink_" + Guid.NewGuid().ToString("N")[..14];   // unique per test: the column is unique
        public LinkResult? Result;
        public readonly List<NewLink> Calls = [];
        public Task<LinkResult> CreateAsync(NewLink link, CancellationToken ct)
        {
            Calls.Add(link);
            return Task.FromResult(Result ?? new LinkResult(true, LinkId, "https://rzp.io/rzp/test", null));
        }
    }

    private sealed class FakeNotifier : IPaymentNotifier
    {
        public int Calls;
        public Task SendLinkAsync(ClaimBalance claim, string payUrl, Guid linkId, CancellationToken ct)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }

    private sealed record Rig(PaymentService Svc, FakeClaims Claims, FakeRazorpay Razorpay, FakeNotifier Notifier, int ClaimId);

    // A random claim id per test, so tests sharing one database never see each other's links.
    private Rig Make(decimal? balance = 25m, string currency = "USD")
    {
        var claimId = Random.Shared.Next(1000, int.MaxValue);
        var claims = new FakeClaims { Balance = new ClaimBalance(claimId, "CLM-2026-004821", 7, balance) };
        var razorpay = new FakeRazorpay();
        var notifier = new FakeNotifier();
        var svc = new PaymentService(fx.Open(), razorpay, claims, notifier,
            Options.Create(new RazorpayOptions { Currency = currency, WebhookSecret = "test-webhook-secret" }), TimeProvider.System,
            NullLogger<PaymentService>.Instance);
        return new Rig(svc, claims, razorpay, notifier, claimId);
    }

    private static string NewId(string prefix) => prefix + Guid.NewGuid().ToString("N")[..16];

    private static PaymentEvent Paid(Rig r, string paymentId, long minor = 2500, string currency = "USD") =>
        new("payment_link.paid", r.Razorpay.LinkId, paymentId, minor, currency);

    private static async Task OpenLink(Rig r)
    {
        var res = await r.Svc.CreateLinkAsync(r.ClaimId, null, default);
        Assert.True(res.Ok);
    }

    // ---- creating links ----

    [FactIfDb]
    public async Task Amount_comes_from_claims_never_from_the_caller()
    {
        var r = Make(25m);
        var res = await r.Svc.CreateLinkAsync(r.ClaimId, "biller@summitbilling.test", default);
        Assert.True(res.Ok);
        Assert.Equal(2500L, r.Razorpay.Calls.Single().AmountMinor);
        Assert.Equal(25m, res.Link!.Amount);
        Assert.Equal(1, r.Notifier.Calls);
    }

    [FactIfDb]
    public async Task No_balance_is_refused_without_calling_razorpay()
    {
        var r = Make(0m);
        var res = await r.Svc.CreateLinkAsync(r.ClaimId, null, default);
        Assert.False(res.Ok);
        Assert.Equal("no-balance", res.Error);
        Assert.Empty(r.Razorpay.Calls);
    }

    [FactIfDb]
    public async Task Unknown_claim_is_refused_without_calling_razorpay()
    {
        var r = Make(25m);
        r.Claims.Balance = null;
        var res = await r.Svc.CreateLinkAsync(r.ClaimId, null, default);
        Assert.Equal("claim-not-found", res.Error);
        Assert.Empty(r.Razorpay.Calls);
    }

    [FactIfDb]
    public async Task Below_the_minimum_is_refused_without_calling_razorpay()
    {
        var r = Make(0.50m);
        var res = await r.Svc.CreateLinkAsync(r.ClaimId, null, default);
        Assert.Equal("below-minimum", res.Error);
        Assert.Empty(r.Razorpay.Calls);
    }

    [FactIfDb]
    public async Task Unsupported_currency_is_refused_without_calling_razorpay()
    {
        var r = Make(25m, "EUR");
        var res = await r.Svc.CreateLinkAsync(r.ClaimId, null, default);
        Assert.Equal("currency-not-supported", res.Error);
        Assert.Empty(r.Razorpay.Calls);
    }

    [FactIfDb]
    public async Task An_open_link_for_the_same_balance_is_reused()
    {
        var r = Make(25m);
        var first = await r.Svc.CreateLinkAsync(r.ClaimId, null, default);
        var second = await r.Svc.CreateLinkAsync(r.ClaimId, null, default);
        Assert.False(first.Reused);
        Assert.True(second.Reused);
        Assert.Equal(first.Link!.Id, second.Link!.Id);
        Assert.Single(r.Razorpay.Calls);
        Assert.Equal(1, r.Notifier.Calls);
    }

    [FactIfDb]
    public async Task A_provider_failure_marks_the_link_error_and_sends_no_message()
    {
        var r = Make(25m);
        r.Razorpay.Result = new LinkResult(false, null, null, "BAD_REQUEST_ERROR");
        var res = await r.Svc.CreateLinkAsync(r.ClaimId, null, default);
        Assert.False(res.Ok);
        Assert.Equal("BAD_REQUEST_ERROR", res.Error);
        Assert.Equal(0, r.Notifier.Calls);
        using var check = fx.Open();
        Assert.Equal("error", (await check.Links.SingleAsync(l => l.ClaimId == r.ClaimId)).Status);
    }

    // ---- webhooks ----

    [FactIfDb]
    public async Task A_paid_webhook_applies_once()
    {
        var r = Make(25m);
        await OpenLink(r);
        var payId = NewId("pay_");
        var outcome = await r.Svc.HandleWebhookAsync(NewId("evt_"), Paid(r, payId), default);
        Assert.Equal(WebhookOutcome.Applied, outcome);
        Assert.Equal(new ApplyPayment(payId, r.ClaimId, 25m, "USD"), r.Claims.Applied.Single());
        using var check = fx.Open();
        Assert.Equal(1, await check.Payments.CountAsync(p => p.ClaimId == r.ClaimId));
        Assert.Equal("paid", (await check.Links.SingleAsync(l => l.ClaimId == r.ClaimId)).Status);
    }

    [FactIfDb]
    public async Task The_same_event_id_twice_applies_once()
    {
        var r = Make(25m);
        await OpenLink(r);
        var eventId = NewId("evt_");
        var ev = Paid(r, NewId("pay_"));
        Assert.Equal(WebhookOutcome.Applied, await r.Svc.HandleWebhookAsync(eventId, ev, default));
        Assert.Equal(WebhookOutcome.Duplicate, await r.Svc.HandleWebhookAsync(eventId, ev, default));
        Assert.Single(r.Claims.Applied);
    }

    [FactIfDb]
    public async Task A_new_event_id_with_the_same_payment_id_applies_once()
    {
        var r = Make(25m);
        await OpenLink(r);
        var payId = NewId("pay_");
        Assert.Equal(WebhookOutcome.Applied, await r.Svc.HandleWebhookAsync(NewId("evt_"), Paid(r, payId), default));
        Assert.Equal(WebhookOutcome.Duplicate, await r.Svc.HandleWebhookAsync(NewId("evt_"), Paid(r, payId), default));
        Assert.Single(r.Claims.Applied);
    }

    [FactIfDb]
    public async Task When_claims_refuses_nothing_is_saved_so_a_retry_works()
    {
        var r = Make(25m);
        await OpenLink(r);
        r.Claims.Accept = false;
        var eventId = NewId("evt_");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            r.Svc.HandleWebhookAsync(eventId, Paid(r, NewId("pay_")), default));
        using var check = fx.Open();
        Assert.False(await check.Events.AnyAsync(e => e.EventId == eventId));
        Assert.Equal(0, await check.Payments.CountAsync(p => p.ClaimId == r.ClaimId));
        Assert.Equal("created", (await check.Links.SingleAsync(l => l.ClaimId == r.ClaimId)).Status);
    }

    [FactIfDb]
    public async Task A_wrong_currency_is_not_applied()
    {
        var r = Make(25m);
        await OpenLink(r);
        var outcome = await r.Svc.HandleWebhookAsync(NewId("evt_"), Paid(r, NewId("pay_"), 2500, "INR"), default);
        Assert.Equal(WebhookOutcome.CurrencyMismatch, outcome);
        Assert.Empty(r.Claims.Applied);
    }

    [FactIfDb]
    public async Task A_wrong_amount_is_not_applied()
    {
        var r = Make(25m);
        await OpenLink(r);
        var outcome = await r.Svc.HandleWebhookAsync(NewId("evt_"), Paid(r, NewId("pay_"), 4700), default);
        Assert.Equal(WebhookOutcome.AmountMismatch, outcome);
        Assert.Empty(r.Claims.Applied);
    }

    [FactIfDb]
    public async Task An_unknown_link_is_not_applied()
    {
        var r = Make(25m);
        var ev = new PaymentEvent("payment_link.paid", "plink_nope", NewId("pay_"), 2500, "USD");
        Assert.Equal(WebhookOutcome.UnknownLink, await r.Svc.HandleWebhookAsync(NewId("evt_"), ev, default));
        Assert.Empty(r.Claims.Applied);
    }

    [FactIfDb]
    public async Task Cancelled_then_expired_stays_cancelled()
    {
        var r = Make(25m);
        await OpenLink(r);
        await r.Svc.HandleWebhookAsync(NewId("evt_"), new("payment_link.cancelled", r.Razorpay.LinkId, null, 0, null), default);
        await r.Svc.HandleWebhookAsync(NewId("evt_"), new("payment_link.expired", r.Razorpay.LinkId, null, 0, null), default);
        using var check = fx.Open();
        Assert.Equal("cancelled", (await check.Links.SingleAsync(l => l.ClaimId == r.ClaimId)).Status);
    }

    [FactIfDb]
    public async Task A_paid_link_stays_paid_when_it_later_expires()
    {
        var r = Make(25m);
        await OpenLink(r);
        await r.Svc.HandleWebhookAsync(NewId("evt_"), Paid(r, NewId("pay_")), default);
        await r.Svc.HandleWebhookAsync(NewId("evt_"), new("payment_link.expired", r.Razorpay.LinkId, null, 0, null), default);
        using var check = fx.Open();
        Assert.Equal("paid", (await check.Links.SingleAsync(l => l.ClaimId == r.ClaimId)).Status);
    }

    // ---- Day 11: thank-you status, receipts, ledger check ----

    [FactIfDb]
    public async Task The_thank_you_status_follows_the_webhook()
    {
        var r = Make(25m);
        var link = (await r.Svc.CreateLinkAsync(r.ClaimId, null, default)).Link!;

        var before = await r.Svc.StatusByReferenceAsync(link.ReferenceId, default);
        Assert.Equal("created", before!.Status);
        Assert.Null(before.PaymentId);

        await r.Svc.HandleWebhookAsync(NewId("evt_"), Paid(r, NewId("pay_")), default);

        var after = await r.Svc.StatusByReferenceAsync(link.ReferenceId, default);
        Assert.Equal("paid", after!.Status);
        Assert.NotNull(after.PaymentId);
        Assert.False(string.IsNullOrEmpty(after.Sig));
        Assert.Null(await r.Svc.StatusByReferenceAsync("c0-doesnotexist", default));
    }

    [FactIfDb]
    public async Task A_receipt_opens_only_with_its_own_signature()
    {
        var r = Make(25m);
        var link = (await r.Svc.CreateLinkAsync(r.ClaimId, null, default)).Link!;
        await r.Svc.HandleWebhookAsync(NewId("evt_"), Paid(r, NewId("pay_")), default);
        var status = await r.Svc.StatusByReferenceAsync(link.ReferenceId, default);

        var receipt = await r.Svc.GetReceiptAsync(status!.PaymentId!.Value, status.Sig, default);
        Assert.NotNull(receipt);
        Assert.Equal(25m, receipt!.Amount);
        Assert.StartsWith("R-", receipt.ReceiptNumber);
        Assert.Null(await r.Svc.GetReceiptAsync(status.PaymentId.Value, "0000", default));
        Assert.Single(await r.Svc.ReceiptsForClaimAsync(r.ClaimId, default));
    }

    [FactIfDb]
    public async Task The_ledger_check_flags_a_payment_the_claim_never_received()
    {
        var r = Make(25m);
        await OpenLink(r);
        var pid = NewId("pay_");
        await r.Svc.HandleWebhookAsync(NewId("evt_"), Paid(r, pid), default);

        var before = await r.Svc.CheckLedgersAsync(default);
        Assert.Contains(before.Differences, d => d.PaymentId == pid && d.Problem == "missing-in-claims");

        r.Claims.Ledger.Add(new ClaimsPaymentRow(pid, r.ClaimId, 25m, "USD"));
        var after = await r.Svc.CheckLedgersAsync(default);
        Assert.DoesNotContain(after.Differences, d => d.PaymentId == pid);
    }
}
