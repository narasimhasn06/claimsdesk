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

    public sealed record LedgerEntry(string PaymentId, int ClaimId, decimal Amount);
    public sealed record LedgerDifference(string PaymentId, int ClaimId, string Problem, decimal? PaymentsAmount, decimal? ClaimsAmount);
    public sealed record LedgerCheck(int PaymentsCount, int ClaimsCount, decimal PaymentsTotal, decimal ClaimsTotal,
        IReadOnlyList<LedgerDifference> Differences);

    public static class LedgerRules
    {
        /// <summary>Lists the payments one side has and the other lacks, or has with another amount or claim.</summary>
        public static LedgerCheck Compare(IReadOnlyList<LedgerEntry> payments, IReadOnlyList<LedgerEntry> claims)
        {
            var theirs = claims.GroupBy(c => c.PaymentId).ToDictionary(g => g.Key, g => g.First());
            var seen = new HashSet<string>();
            var differences = new List<LedgerDifference>();

            foreach (var p in payments)
            {
                seen.Add(p.PaymentId);
                if (!theirs.TryGetValue(p.PaymentId, out var c))
                    differences.Add(new LedgerDifference(p.PaymentId, p.ClaimId, "missing-in-claims", p.Amount, null));
                else if (c.Amount != p.Amount || c.ClaimId != p.ClaimId)
                    differences.Add(new LedgerDifference(p.PaymentId, p.ClaimId, "different", p.Amount, c.Amount));
            }
            foreach (var c in theirs.Values.Where(x => !seen.Contains(x.PaymentId)))
                differences.Add(new LedgerDifference(c.PaymentId, c.ClaimId, "missing-in-payments", null, c.Amount));

            return new LedgerCheck(payments.Count, claims.Count, payments.Sum(p => p.Amount), claims.Sum(c => c.Amount), differences);
        }
    }
