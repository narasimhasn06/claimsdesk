using System.Globalization;
using System.Text.RegularExpressions;

namespace ClaimsDesk.Notifications.Api.Sms;

public static class SmsRules
{
    private static readonly Regex E164 = new(@"^\+[1-9]\d{7,14}$", RegexOptions.Compiled);
    public static bool IsValidPhone(string? p) => p is not null && E164.IsMatch(p);

    // Twilio's standard opt-out and opt-in words
    public static bool IsStop(string? body) =>
        body?.Trim().ToUpperInvariant() is "STOP" or "STOPALL" or "UNSUBSCRIBE" or "CANCEL" or "END" or "QUIT";
    public static bool IsStart(string? body) =>
        body?.Trim().ToUpperInvariant() is "START" or "YES" or "UNSTOP";

    // WhatsApp addresses look like whatsapp:+919876543210; the app stores and hashes the plain number.
    public const string WhatsAppPrefix = "whatsapp:";

    // Minimum necessary: last four characters of the claim number and an amount. No name, no diagnosis, no payer.
    public static string? Render(string kind, string claimNumber, decimal? balanceDue, string? payUrl = null)
    {
        var tail = claimNumber.Length <= 4 ? claimNumber : claimNumber[^4..];
        var money = (balanceDue ?? 0m).ToString("C2", CultureInfo.GetCultureInfo("en-US"));
        return kind switch
        {
            "ClaimPaid" when balanceDue is > 0 =>
                $"Summit Billing: your claim ending {tail} was processed. You owe {money}. Questions? Call our office.",
            "ClaimPaid" =>
                $"Summit Billing: your claim ending {tail} was paid in full. You owe nothing.",
            "ClaimPartiallyPaid" =>
                $"Summit Billing: your claim ending {tail} was partly paid. You owe {money}. Questions? Call our office.",
            "ClaimDenied" =>
                $"Summit Billing: your claim ending {tail} was not covered. Please call our office; we can help.",
            "PaymentLink" when payUrl is not null =>
                $"Summit Billing: claim ending {tail} has a balance of {money}. Pay securely: {payUrl}",
            _ => null
        };
    }

    public static string NormalizeAddress(string? address)
    {
        var a = (address ?? "").Trim();
        return a.StartsWith(WhatsAppPrefix, StringComparison.OrdinalIgnoreCase) ? a[WhatsAppPrefix.Length..].Trim() : a;
    }

    public static string WhatsAppAddress(string phone) => WhatsAppPrefix + NormalizeAddress(phone);

    public static bool IsSafePayUrl(string? u) =>
    u is { Length: <= 200 } && Uri.TryCreate(u, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
}