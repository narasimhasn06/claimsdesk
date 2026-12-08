using System.Text.RegularExpressions;

namespace ClaimsDesk.Claims.Api.Domain;

public static class ClaimRules
{
    public const string CptPattern = @"^\d{4}[0-9FT]$";                     // 99213, 0001F, 0042T
    public const string IcdPattern = @"^[A-Z][0-9][0-9A-Z](\.[0-9A-Z]{1,4})?$";  // E11.9, I10, M54.50

    private static readonly Dictionary<ClaimStatus, ClaimStatus[]> Next = new()
    {
        [ClaimStatus.Submitted] = [ClaimStatus.InReview, ClaimStatus.Denied],
        [ClaimStatus.InReview] = [ClaimStatus.Paid, ClaimStatus.PartiallyPaid, ClaimStatus.Denied],
        [ClaimStatus.PartiallyPaid] = [ClaimStatus.Paid, ClaimStatus.InReview],
        [ClaimStatus.Denied] = [ClaimStatus.InReview],   // appeal or resubmit
        [ClaimStatus.Paid] = []
    };

    private static readonly Regex DenialCodeRx = new(@"^\s*([A-Za-z]{1,3})\s*-?\s*(\d{1,3})", RegexOptions.Compiled);

    /// <summary>"CO-16 Missing information", "co 16" and "CO-16" all count as the same denial code: CO-16.</summary>
    public static string DenialCode(string reason)
    {
        var m = DenialCodeRx.Match(reason);
        if (m.Success) return $"{m.Groups[1].Value.ToUpperInvariant()}-{m.Groups[2].Value}";
        var first = reason.Trim().Split(' ', 2)[0];
        return first.ToUpperInvariant();
    }

    public static bool CanMove(ClaimStatus from, ClaimStatus to) => Next[from].Contains(to);

    /// <summary>What the patient owes on this claim. The only place that decides it; secondary claims (Phase 3) change this.</summary>
    public static decimal? PatientBalance(InsuranceClaim c) => c.Status switch
    {
        ClaimStatus.Paid or ClaimStatus.PartiallyPaid when c.AllowedAmount is not null
            => Math.Max(0m, c.AllowedAmount.Value - (c.PaidAmount ?? 0m) - c.PatientPaidAmount),
        _ => null
    };
}