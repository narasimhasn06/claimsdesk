using ClaimsDesk.Notifications.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClaimsDesk.Notifications.Api.Sms;

public sealed record ClaimEvent(int ClaimId, string ClaimNumber, int PatientId, string Status, decimal? BalanceDue, string EventKey);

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
            _ => null
        };
        if (kind is null) return;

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

        var channel = channels.FirstOrDefault(c => c.Name == contact!.Channel);
        var text = SmsRules.Render(kind, e.ClaimNumber, e.BalanceDue);
        if (channel is null || text is null)
        {
            msg.Status = "skipped"; msg.ErrorCode = channel is null ? "no-channel" : "no-template"; msg.StatusAt = now;
            await db.SaveChangesAsync(ct);
            return;
        }

        var callback = $"{twilio.Value.PublicBaseUrl.TrimEnd('/')}/api/sms/status";
        var result = await channel.SendAsync(contact!.Phone, text, callback, ct);
        msg.Status = result.Ok ? "sent" : "failed";
        msg.ProviderId = result.ProviderId;
        msg.ErrorCode = result.ErrorCode;
        msg.StatusAt = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
    }
}