namespace ClaimsDesk.Claims.Api.Domain;

public sealed record ReconRow(int ClaimId, string ClaimNumber, string Payer, ClaimStatus Status,
    decimal Billed, decimal? Allowed, decimal Adjustment, decimal InsurerPaid, decimal PatientPaid,
    decimal OpenBalance, decimal Difference, string State);

public sealed record ReconTotals(int Claims, decimal Billed, decimal Adjustments, decimal Allowed,
    decimal InsurerPaid, decimal PatientPaid, decimal Collected, decimal OpenBalance,
    decimal DeniedBilled, decimal PendingBilled, int Checks);

public static class ReconciliationRules
{
    public const string Check = "Check", PatientOwes = "Patient owes", Settled = "Settled",
        Denied = "Denied", Pending = "Pending";

    /// <summary>One claim, billed to collected. The only place that decides a claim's reconciliation state.</summary>
    public static ReconRow Row(InsuranceClaim c, string payer)
    {
        var paidStatus = c.Status is ClaimStatus.Paid or ClaimStatus.PartiallyPaid;
        var counted = paidStatus && c.AllowedAmount is not null;
        var allowed = c.AllowedAmount ?? 0m;
        var insurerPaid = paidStatus ? (c.PaidAmount ?? 0m) : 0m;
        var open = ClaimRules.PatientBalance(c) ?? 0m;
        var adjustment = counted ? c.BilledAmount - allowed : 0m;
        var difference = counted ? allowed - insurerPaid - c.PatientPaidAmount - open : 0m;

        var state = c.Status switch
        {
            ClaimStatus.Denied => Denied,
            ClaimStatus.Submitted or ClaimStatus.InReview => Pending,
            _ when !counted => Check,               // paid with no allowed amount: something is missing
            _ when difference != 0m => Check,       // overpaid, or the parts do not add up
            _ when open > 0m => PatientOwes,
            _ => Settled
        };
        return new ReconRow(c.Id, c.ClaimNumber, payer, c.Status, c.BilledAmount,
            counted ? allowed : null, adjustment, insurerPaid, c.PatientPaidAmount, open, difference, state);
    }

    public static ReconTotals Totals(IReadOnlyList<ReconRow> rows) => new(
        rows.Count,
        rows.Sum(r => r.Billed),
        rows.Sum(r => r.Adjustment),
        rows.Sum(r => r.Allowed ?? 0m),
        rows.Sum(r => r.InsurerPaid),
        rows.Sum(r => r.PatientPaid),
        rows.Sum(r => r.InsurerPaid + r.PatientPaid),
        rows.Sum(r => r.OpenBalance),
        rows.Where(r => r.State == Denied).Sum(r => r.Billed),
        rows.Where(r => r.State == Pending).Sum(r => r.Billed),
        rows.Count(r => r.State == Check));
}
