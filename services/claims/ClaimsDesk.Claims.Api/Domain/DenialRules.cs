namespace ClaimsDesk.Claims.Api.Domain;

public sealed record DeniedClaim(int Id, string ClaimNumber, string Reason, DateTime DeniedOn);
public sealed record ClaimRef(int Id, string ClaimNumber);
public sealed record DenialGroup(string Code, string Reason, int Count, List<ClaimRef> Claims);

public static class DenialRules
{
    public const int MaxClaimsPerGroup = 10;
    public const int MaxGroups = 10;

    /// <summary>Denials whose denied-on date falls inside [from, to], grouped by denial code, biggest group first.</summary>
    public static (int Total, List<DenialGroup> Groups) Build(IEnumerable<DeniedClaim> denied, DateOnly from, DateOnly to)
    {
        var inRange = denied
            .Where(c => !string.IsNullOrWhiteSpace(c.Reason))
            .Where(c =>
            {
                var day = DateOnly.FromDateTime(c.DeniedOn);
                return day >= from && day <= to;
            })
            .ToList();

        var groups = inRange
            .GroupBy(c => ClaimRules.DenialCode(c.Reason))
            .Select(g => new DenialGroup(
                g.Key,
                // show the most common full wording for this code
                g.GroupBy(c => c.Reason.Trim()).OrderByDescending(x => x.Count()).ThenBy(x => x.Key).First().Key,
                g.Count(),
                g.OrderBy(c => c.ClaimNumber).Take(MaxClaimsPerGroup).Select(c => new ClaimRef(c.Id, c.ClaimNumber)).ToList()))
            .OrderByDescending(x => x.Count).ThenBy(x => x.Code)
            .Take(MaxGroups)
            .ToList();

        return (inRange.Count, groups);
    }
}
