using ClaimsDesk.Notifications.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClaimsDesk.Notifications.Api.Sms;

public sealed record ClaimEvent(int ClaimId, string ClaimNumber, int PatientId, string Status,
    decimal? BalanceDue, string EventKey, string? PayUrl = null);

public sealed class MessageService(NotificationsDb db, IEnumerable<IMessageChannel> channels,
    IOptions<TwilioOptions> twilio, TimeProvider time, ILogger<MessageService> log)
{
    public async Task HandleClaimEventAsync(ClaimEvent e, CancellationToken ct)
    {
        var kind = e.Status switch
        {
            "Paid" => "ClaimPaid",
            "PartiallyPaid" => "ClaimPartiallyPaid",
            "Denied" => "ClaimDenied",
            "PaymentLink" => "PaymentLink",
            _ => null
        };
        if (kind is null) return;

        if (kind == "PaymentLink" && !SmsRules.IsSafePayUrl(e.PayUrl)) return;

        var now = time.GetUtcNow().UtcDateTime;
        var contact = await db.Contacts.AsNoTracking().FirstOrDefaultAsync(c => c.PatientId == e.PatientId, ct);

        string? skip = contact is null || contact.Channel == "none" ? "no-contact"
                     : contact.OptedOut ? "opted-out"
                     : null;

        // Written first, so the unique index on (EventKey, Channel) makes a retry of the same event harmless.
        var msg = new OutboundMessage
        {
            CreatedAt = now, EventKey = e.EventKey, Kind = kind,
            Channel = contact?.Channel is { Length: > 0 } ch && ch != "none" ? ch : "sms",
            ClaimId = e.ClaimId, PatientId = e.PatientId,
            Status = skip is null ? "queued" : "skipped", ErrorCode = skip, StatusAt = now
        };
        db.Messages.Add(msg);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            log.LogInformation("Duplicate claim event {EventKey}; nothing sent", e.EventKey);
            return;
        }
        if (skip is not null) return;

        var text = SmsRules.Render(kind, e.ClaimNumber, e.BalanceDue, e.PayUrl);
        if (text is null)
        {
            msg.Status = "skipped"; msg.ErrorCode = "no-template"; msg.StatusAt = now;
            await db.SaveChangesAsync(ct);
            return;
        }

        // Quiet hours: keep the text (encrypted) and let the worker send it when the window ends.
        var release = QuietHours.ReleaseAt(now, contact!.QuietStartHour, contact.QuietEndHour, contact.TimeZone);
        if (release is not null)
        {
            msg.Status = "deferred"; msg.SendAfter = release; msg.Body = text; msg.StatusAt = now;
            await db.SaveChangesAsync(ct);
            return;
        }

        await DispatchAsync(msg, contact.Phone, text, ct);
    }

    // Sends one message row and records the outcome. The text is dropped once it has gone.
    private async Task DispatchAsync(OutboundMessage msg, string phone, string text, CancellationToken ct)
    {
        var channel = channels.FirstOrDefault(c => c.Name == msg.Channel);
        if (channel is null)
        {
            msg.Status = "skipped"; msg.ErrorCode = "no-channel"; msg.Body = null; msg.SendAfter = null;
            msg.StatusAt = time.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(ct);
            return;
        }

        var callback = $"{twilio.Value.PublicBaseUrl.TrimEnd('/')}/api/sms/status";
        var result = await channel.SendAsync(phone, text, callback, ct);
        msg.Status = result.Ok ? "sent" : "failed";
        msg.ProviderId = result.ProviderId;
        msg.ErrorCode = result.ErrorCode;
        msg.Body = null;
        msg.SendAfter = null;
        msg.StatusAt = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
    }

    // Called by the worker. Sends deferred messages whose quiet hours have ended; returns how many it looked at.
    public async Task<int> SendDueAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var due = await db.Messages
            .Where(m => m.Status == "deferred" && m.SendAfter <= now)
            .OrderBy(m => m.SendAfter).Take(20).ToListAsync(ct);

        foreach (var msg in due)
        {
            var contact = await db.Contacts.AsNoTracking().FirstOrDefaultAsync(c => c.PatientId == msg.PatientId, ct);
            string? skip = contact is null || contact.Channel == "none" ? "no-contact"
                         : contact.OptedOut ? "opted-out"
                         : msg.Body is null ? "no-text"
                         : null;
            if (skip is not null)
            {
                msg.Status = "skipped"; msg.ErrorCode = skip; msg.Body = null; msg.SendAfter = null; msg.StatusAt = now;
                await db.SaveChangesAsync(ct);
                continue;
            }

            // The patient may have changed their quiet hours while the message waited: honour the new ones.
            var release = QuietHours.ReleaseAt(now, contact!.QuietStartHour, contact.QuietEndHour, contact.TimeZone);
            if (release is not null)
            {
                msg.SendAfter = release;
                await db.SaveChangesAsync(ct);
                continue;
            }

            await DispatchAsync(msg, contact.Phone, msg.Body!, ct);
        }
        return due.Count;
    }
}