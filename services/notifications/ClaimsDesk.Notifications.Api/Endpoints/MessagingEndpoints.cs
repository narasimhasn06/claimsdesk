using System.Security.Cryptography;
using System.Text;
using ClaimsDesk.Notifications.Api.Data;
using ClaimsDesk.Notifications.Api.Sms;
using ClaimsDesk.Shared.Audit;
using ClaimsDesk.Shared.Auth;
using ClaimsDesk.Shared.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Twilio.Security;

namespace ClaimsDesk.Notifications.Api.Endpoints;

public sealed record ContactRequest(string? Phone, string? Channel, int? QuietStartHour, int? QuietEndHour, string? TimeZone);
public sealed record ContactView(string Channel, bool OptedOut, string PhoneMasked, int? QuietStartHour, int? QuietEndHour, string TimeZone);
public sealed record MessageLogRow(long Id, DateTime At, string Kind, string Channel, int ClaimId, string Status, string? ErrorCode);

public static class MessagingEndpoints
{
    public static void MapMessagingEndpoints(this WebApplication app)
    {
        // Claims service only (not routed by the gateway); Twilio's two callbacks; everything else is Admin.
        app.MapPost("/internal/claim-events", ReceiveClaimEvent).AllowAnonymous();
        app.MapPost("/api/sms/status", SmsStatus).AllowAnonymous().DisableAntiforgery();
        app.MapPost("/api/sms/inbound", SmsInbound).AllowAnonymous().DisableAntiforgery();

        var g = app.MapGroup("/api/messaging").RequireAuthorization(Policies.Admin);
        g.MapGet("/log", Log);
        g.MapPut("/contacts/{patientId:int}", PutContact);
        g.MapGet("/contacts/{patientId:int}", GetContact);
    }

    private static async Task<IResult> ReceiveClaimEvent(HttpRequest req, ClaimEvent body, MessageService svc,
        IOptions<MessagingOptions> opt, CancellationToken ct)
    {
        var sent = Encoding.UTF8.GetBytes(req.Headers["X-Event-Secret"].ToString());
        var expected = Encoding.UTF8.GetBytes(opt.Value.EventSecret);
        if (expected.Length == 0 || !CryptographicOperations.FixedTimeEquals(sent, expected))
            return Results.Unauthorized();
        await svc.HandleClaimEventAsync(body, ct);
        return Results.Accepted();
    }

    // Twilio signs every callback. Rebuild the public URL from settings (not Request.Host, which differs behind
    // Render's proxy) and pass every form field to the SDK validator, as Twilio advises.
    private static async Task<(bool Ok, Dictionary<string, string> Form)> ValidateTwilio(
        HttpRequest req, IOptions<TwilioOptions> twilio, CancellationToken ct)
    {
        if (!req.HasFormContentType) return (false, new());
        var form = (await req.ReadFormAsync(ct)).ToDictionary(k => k.Key, v => v.Value.ToString());
        var signature = req.Headers["X-Twilio-Signature"].ToString();
        var url = twilio.Value.PublicBaseUrl.TrimEnd('/') + req.Path;
        var ok = twilio.Value.AuthToken.Length > 0 && signature.Length > 0
                 && new RequestValidator(twilio.Value.AuthToken).Validate(url, form, signature);
        return (ok, form);
    }

    // Never move a status backwards: delivered stays delivered.
    private static int Rank(string? s) => s switch
    {
        "queued" or "accepted" or "scheduled" => 1,
        "sending" => 2,
        "sent" => 3,
        "undelivered" or "failed" => 4,
        "delivered" => 5,
        "read" => 6,
        _ => 0
    };

    private static async Task<IResult> SmsStatus(HttpRequest req, NotificationsDb db, IOptions<TwilioOptions> twilio,
        TimeProvider clock, ILoggerFactory logs, CancellationToken ct)
    {
        var (ok, form) = await ValidateTwilio(req, twilio, ct);
        if (!ok)
        {
            logs.CreateLogger("ClaimsDesk.Sms").LogWarning("SMS status callback rejected: bad signature");
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }
        form.TryGetValue("MessageSid", out var sid);
        form.TryGetValue("MessageStatus", out var status);
        form.TryGetValue("ErrorCode", out var code);
        if (string.IsNullOrEmpty(sid) || string.IsNullOrEmpty(status)) return Results.NoContent();

        var m = await db.Messages.FirstOrDefaultAsync(x => x.ProviderId == sid, ct);
        if (m is not null && Rank(status) > Rank(m.Status))
        {
            m.Status = status;
            if (!string.IsNullOrEmpty(code)) m.ErrorCode = code;
            m.StatusAt = clock.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(ct);
        }
        return Results.NoContent();
    }

    private static async Task<IResult> SmsInbound(HttpRequest req, NotificationsDb db, FieldCipher cipher,
        IOptions<TwilioOptions> twilio, IAuditLog audit, TimeProvider clock, ILoggerFactory logs, CancellationToken ct)
    {
        var (ok, form) = await ValidateTwilio(req, twilio, ct);
        if (!ok)
        {
            logs.CreateLogger("ClaimsDesk.Sms").LogWarning("Inbound SMS rejected: bad signature");
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }
        form.TryGetValue("From", out var from);
        form.TryGetValue("Body", out var body);
        var stop = SmsRules.IsStop(body);
        var start = SmsRules.IsStart(body);
        if (!string.IsNullOrWhiteSpace(from) && (stop || start))
        {
            var hash = cipher.Hash(SmsRules.NormalizeAddress(from));
            var now = clock.GetUtcNow().UtcDateTime;
            var contacts = await db.Contacts.Where(c => c.PhoneHash == hash).ToListAsync(ct);
            foreach (var c in contacts)
            {
                c.OptedOut = stop;
                c.OptedOutAt = stop ? now : null;
                c.UpdatedAt = now;
            }
            if (contacts.Count > 0) await db.SaveChangesAsync(ct);
            foreach (var c in contacts)
                await audit.WriteAsync(stop ? "OptOut" : "OptIn", "PatientContact", c.PatientId.ToString(), "inbound keyword");
        }
        // Twilio sends its own automatic STOP/START reply, so ours is empty.
        return Results.Content("<Response/>", "text/xml");
    }

    private static async Task<IResult> Log(NotificationsDb db, CancellationToken ct) =>
        Results.Ok(await db.Messages.AsNoTracking().OrderByDescending(m => m.Id).Take(100)
            .Select(m => new MessageLogRow(m.Id, m.CreatedAt, m.Kind, m.Channel, m.ClaimId, m.Status, m.ErrorCode))
            .ToListAsync(ct));

        private static async Task<IResult> PutContact(int patientId, ContactRequest req, NotificationsDb db, FieldCipher cipher,
        IAuditLog audit, TimeProvider clock, CancellationToken ct)
    {
        var phone = req.Phone?.Trim();
        var channel = (req.Channel ?? "sms").Trim().ToLowerInvariant();
        var zone = string.IsNullOrWhiteSpace(req.TimeZone) ? "UTC" : req.TimeZone.Trim();
        var problems = new Dictionary<string, string[]>();
        if (!SmsRules.IsValidPhone(phone))
            problems["phone"] = ["Use international format, for example +919876543210."];
        if (channel is not ("sms" or "whatsapp" or "none"))
            problems["channel"] = ["Use sms, whatsapp or none."];
        if ((req.QuietStartHour is null) != (req.QuietEndHour is null))
            problems["quiet"] = ["Give both a start and an end hour, or neither."];
        else if (req.QuietStartHour is not null
                 && (req.QuietStartHour is < 0 or > 23 || req.QuietEndHour is < 0 or > 23 || req.QuietStartHour == req.QuietEndHour))
            problems["quiet"] = ["Hours run from 0 to 23, and start and end must differ."];
        if (!QuietHours.IsValidZone(zone))
            problems["timeZone"] = ["Use a time zone id such as Asia/Kolkata or America/New_York."];
        if (problems.Count > 0) return Results.ValidationProblem(problems);

        var c = await db.Contacts.FirstOrDefaultAsync(x => x.PatientId == patientId, ct);
        if (c is null) { c = new PatientContact { PatientId = patientId }; db.Contacts.Add(c); }

        var hash = cipher.Hash(phone!);
        if (c.PhoneHash != hash) { c.OptedOut = false; c.OptedOutAt = null; }   // a new number starts fresh; the same number keeps its STOP
        c.Phone = phone!;
        c.PhoneHash = hash;
        c.Channel = channel;
        c.QuietStartHour = req.QuietStartHour;
        c.QuietEndHour = req.QuietEndHour;
        c.TimeZone = zone;
        c.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("ContactChange", "PatientContact", patientId.ToString(), "contact updated");   // never the number
        return Results.Ok(ToView(c));
    }

    private static async Task<IResult> GetContact(int patientId, NotificationsDb db, CancellationToken ct)
    {
        var c = await db.Contacts.AsNoTracking().FirstOrDefaultAsync(x => x.PatientId == patientId, ct);
        return Results.Ok(c is null ? new ContactView("none", false, "", null, null, "UTC") : ToView(c));
    }

    private static ContactView ToView(PatientContact c) =>
        new(c.Channel, c.OptedOut, c.Phone.Length >= 2 ? "*********" + c.Phone[^2..] : "",
            c.QuietStartHour, c.QuietEndHour, string.IsNullOrEmpty(c.TimeZone) ? "UTC" : c.TimeZone);
}