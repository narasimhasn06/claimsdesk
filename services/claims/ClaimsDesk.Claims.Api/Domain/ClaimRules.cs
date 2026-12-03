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

    public static bool CanMove(ClaimStatus from, ClaimStatus to) => Next[from].Contains(to);
}