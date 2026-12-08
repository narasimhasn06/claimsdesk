namespace ClaimsDesk.Payments.Api.Razorpay;

public static class PaymentRules
{
    public const long MinMinorUnits = 100;          // Razorpay's minimum, 1.00 in the smallest unit

    public static bool IsSupportedCurrency(string? c) => c is "USD" or "INR";

    public static long ToMinorUnits(decimal amount) =>
        (long)Math.Round(amount * 100m, 0, MidpointRounding.AwayFromZero);

    public static decimal FromMinorUnits(long minor) => minor / 100m;

    // reference_id: at most 40 characters and unique per link: "c16-" plus a random id, cut to 40.
    public static string NewReferenceId(int claimId, Guid? random = null)
    {
        var raw = $"c{claimId}-{(random ?? Guid.NewGuid()):N}";
        return raw.Length <= 40 ? raw : raw[..40];
    }

    // Minimum necessary: the last four characters of the claim number, never a name.
    public static string Last4(string claimNumber) =>
        claimNumber.Length <= 4 ? claimNumber : claimNumber[^4..];

    public static string Describe(string claimNumber) => $"Patient balance, claim {Last4(claimNumber)}";
}