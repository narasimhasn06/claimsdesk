using ClaimsDesk.Payments.Api.Clients;
using ClaimsDesk.Payments.Api.Data;
using ClaimsDesk.Payments.Api.Razorpay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClaimsDesk.Payments.Api;

public enum WebhookOutcome { Applied, Duplicate, Ignored, UnknownLink, CurrencyMismatch, AmountMismatch }

public sealed record CreateLinkResult(bool Ok, string? Error, PaymentLink? Link, bool Reused);
public sealed record LinkView(Guid Id, DateTime CreatedAt, string Status, decimal Amount, string Currency, string? ShortUrl, string? ErrorCode);

public sealed class PaymentService(PaymentsDb db, IRazorpayLinks razorpay, IClaimsClient claims,
    IPaymentNotifier notifier, IOptions<RazorpayOptions> options, TimeProvider clock, ILogger<PaymentService> log)
{
    public async Task<CreateLinkResult> CreateLinkAsync(int claimId, string? createdBy, CancellationToken ct)
    {
        var claim = await claims.GetBalanceAsync(claimId, ct);
        if (claim is null) return new(false, "claim-not-found", null, false);
        if (claim.BalanceDue is null or <= 0m) return new(false, "no-balance", null, false);
        var balance = claim.BalanceDue.Value;

        var currency = options.Value.Currency;
        if (!PaymentRules.IsSupportedCurrency(currency)) return new(false, "currency-not-supported", null, false);
        var minor = PaymentRules.ToMinorUnits(balance);
        if (minor < PaymentRules.MinMinorUnits) return new(false, "below-minimum", null, false);

        // Test mode allows 30 links, so an open link for the same balance is reused.
        var open = await db.Links
            .Where(l => l.ClaimId == claimId && l.Status == "created" && l.ShortUrl != null
                        && l.Amount == balance && l.Currency == currency)
            .OrderByDescending(l => l.CreatedAt).FirstOrDefaultAsync(ct);
        if (open is not null) return new(true, null, open, true);

        var link = new PaymentLink
        {
            ClaimId = claimId, PatientId = claim.PatientId, Amount = balance, Currency = currency,
            ReferenceId = PaymentRules.NewReferenceId(claimId), CreatedBy = createdBy,
            CreatedAt = clock.GetUtcNow().UtcDateTime
        };
        db.Links.Add(link);
        await db.SaveChangesAsync(ct);          // saved first: a webhook can never arrive for a link we don't know

        var made = await razorpay.CreateAsync(
            new NewLink(minor, currency, link.ReferenceId, PaymentRules.Describe(claim.ClaimNumber)), ct);
        if (!made.Ok)
        {
            link.Status = "error";
            link.ErrorCode = made.Error;
            await db.SaveChangesAsync(ct);
            return new(false, made.Error ?? "error", link, false);
        }

        link.ProviderLinkId = made.Id;
        link.ShortUrl = made.ShortUrl;
        await db.SaveChangesAsync(ct);
        await notifier.SendLinkAsync(claim, link.ShortUrl!, link.Id, ct);     // best effort, never throws
        return new(true, null, link, false);
    }

    public async Task<WebhookOutcome> HandleWebhookAsync(string eventId, PaymentEvent ev, CancellationToken ct)
    {
        if (await db.Events.AnyAsync(e => e.EventId == eventId, ct)) return WebhookOutcome.Duplicate;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        db.Events.Add(new WebhookEvent { EventId = eventId, Type = ev.Type, ReceivedAt = now });

        var outcome = WebhookOutcome.Ignored;
        var link = ev.LinkId is null ? null : await db.Links.FirstOrDefaultAsync(l => l.ProviderLinkId == ev.LinkId, ct);
        if (ev.LinkId is not null && link is null) outcome = WebhookOutcome.UnknownLink;

        if (link is not null)
        {
            switch (ev.Type)
            {
                case "payment_link.paid" when ev.PaymentId is not null:
                    if (!string.Equals(ev.Currency, link.Currency, StringComparison.OrdinalIgnoreCase))
                    {
                        outcome = WebhookOutcome.CurrencyMismatch;
                        break;
                    }
                    if (PaymentRules.FromMinorUnits(ev.AmountMinor) != link.Amount)
                    {
                        log.LogWarning("Webhook {EventId}: paid amount does not match link {LinkId}; not applied, needs review", eventId, link.ProviderLinkId);
                        outcome = WebhookOutcome.AmountMismatch;
                        break;
                    }
                    if (await db.Payments.AnyAsync(p => p.ProviderPaymentId == ev.PaymentId, ct))
                    {
                        outcome = WebhookOutcome.Duplicate;
                        break;
                    }
                    var amount = PaymentRules.FromMinorUnits(ev.AmountMinor);
                    if (amount <= 0m) break;

                    db.Payments.Add(new CollectedPayment
                    {
                        PaymentLinkId = link.Id, ClaimId = link.ClaimId, ProviderPaymentId = ev.PaymentId,
                        Amount = amount, Currency = link.Currency, PaidAt = now
                    });
                    link.Status = "paid";
                    if (!await claims.ApplyPaymentAsync(new ApplyPayment(ev.PaymentId, link.ClaimId, amount, link.Currency), ct))
                        throw new InvalidOperationException("The Claims service did not accept the payment.");
                    outcome = WebhookOutcome.Applied;
                    break;
                case "payment_link.expired":
                    if (link.Status == "created") link.Status = "expired";
                    break;
                case "payment_link.cancelled":
                    if (link.Status == "created") link.Status = "cancelled";
                    break;
            }
        }

        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException)
        {
            return WebhookOutcome.Duplicate;     // a parallel delivery of the same event won the race
        }
        log.LogInformation("Webhook {EventId} ({Type}): {Outcome}", eventId, ev.Type, outcome);
        return outcome;
    }

    public Task<List<LinkView>> ListForClaimAsync(int claimId, CancellationToken ct) =>
        db.Links.AsNoTracking().Where(l => l.ClaimId == claimId)
            .OrderByDescending(l => l.CreatedAt).Take(20)
            .Select(l => new LinkView(l.Id, l.CreatedAt, l.Status, l.Amount, l.Currency, l.ShortUrl, l.ErrorCode))
            .ToListAsync(ct);
}