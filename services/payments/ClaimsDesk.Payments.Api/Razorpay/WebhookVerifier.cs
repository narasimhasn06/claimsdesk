using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ClaimsDesk.Payments.Api.Razorpay;

public sealed record PaymentEvent(string Type, string? LinkId, string? PaymentId, long AmountMinor, string? Currency);

public static class WebhookVerifier
{
    public static string Sign(byte[] body, string secret)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return Convert.ToHexString(hmac.ComputeHash(body)).ToLowerInvariant();
    }

    public static bool IsValid(byte[] body, string? signature, string secret)
    {
        if (string.IsNullOrEmpty(secret) || string.IsNullOrWhiteSpace(signature)) return false;
        var expected = Encoding.ASCII.GetBytes(Sign(body, secret));
        var given = Encoding.ASCII.GetBytes(signature.Trim().ToLowerInvariant());
        return CryptographicOperations.FixedTimeEquals(expected, given);   // different lengths return false
    }

    // Reads only the fields we use. Returns null when the body is not an event.
    public static PaymentEvent? Parse(byte[] body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var type = Text(root, "event");
            if (type is null) return null;
            return new PaymentEvent(
                type,
                Text(root, "payload", "payment_link", "entity", "id"),
                Text(root, "payload", "payment", "entity", "id"),
                Number(root, "payload", "payment", "entity", "amount"),
                Text(root, "payload", "payment", "entity", "currency"));
        }
        catch (JsonException) { return null; }
    }

    private static JsonElement? Dig(JsonElement e, params string[] path)
    {
        foreach (var p in path)
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(p, out e)) return null;
        return e;
    }

    private static string? Text(JsonElement e, params string[] path) =>
        Dig(e, path) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

    private static long Number(JsonElement e, params string[] path) =>
        Dig(e, path) is { ValueKind: JsonValueKind.Number } v && v.TryGetInt64(out var n) ? n : 0;
}