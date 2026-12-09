using System.Security.Cryptography;
using System.Text;

namespace ClaimsDesk.Payments.Api.Razorpay;

public static class Receipts
{
    // "pay_Abc123" becomes "R-ABC123". Unique because Razorpay's payment id is unique, and nothing to store.
    public static string Number(string providerPaymentId)
    {
        var id = providerPaymentId.StartsWith("pay_", StringComparison.OrdinalIgnoreCase)
            ? providerPaymentId[4..] : providerPaymentId;
        return "R-" + id.ToUpperInvariant();
    }

    // Only someone who was handed the link can open the receipt. No key set means no receipt links at all.
    public static string Sign(Guid paymentId, string key)
    {
        if (string.IsNullOrEmpty(key)) return "";
        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key),
            Encoding.UTF8.GetBytes("receipt:" + paymentId.ToString("N")));
        return Convert.ToHexString(mac)[..32].ToLowerInvariant();
    }

    public static bool Verify(Guid paymentId, string? signature, string key)
    {
        var expected = Sign(paymentId, key);
        if (expected.Length == 0 || signature is null || signature.Length != expected.Length) return false;
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(signature.ToLowerInvariant()));
    }
}