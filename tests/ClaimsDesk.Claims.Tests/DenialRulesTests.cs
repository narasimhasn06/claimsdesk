using ClaimsDesk.Claims.Api.Domain;

namespace ClaimsDesk.Claims.Tests;

public class DenialRulesTests
{
    private static readonly DateOnly From = new(2026, 12, 1);
    private static readonly DateOnly To = new(2026, 12, 9);

    private static DeniedClaim D(int id, string reason, int day) =>
        new(id, $"CLM-2026-{id:D5}", reason, new DateTime(2026, 12, day, 10, 0, 0, DateTimeKind.Utc));

    [Fact]
    public void Wordings_of_one_code_are_one_group_with_the_commonest_wording()
    {
        var (total, groups) = DenialRules.Build(
            [D(1, "CO-16 Missing information", 2), D(2, "co 16", 3), D(3, "CO-16 Missing information", 4),
             D(4, "CO-50 Not medically necessary", 5)], From, To);

        Assert.Equal(4, total);
        Assert.Equal(2, groups.Count);
        Assert.Equal("CO-16", groups[0].Code);
        Assert.Equal(3, groups[0].Count);
        Assert.Equal("CO-16 Missing information", groups[0].Reason);
    }

    [Fact]
    public void Only_denials_inside_the_range_count_and_both_ends_are_included()
    {
        var (total, _) = DenialRules.Build(
        [
            new DeniedClaim(1, "CLM-2026-00001", "CO-16", new DateTime(2026, 11, 30, 23, 59, 0, DateTimeKind.Utc)),
            D(2, "CO-16", 1),
            D(3, "CO-16", 9),
            new DeniedClaim(4, "CLM-2026-00004", "CO-16", new DateTime(2026, 12, 10, 0, 1, 0, DateTimeKind.Utc))
        ], From, To);

        Assert.Equal(2, total);
    }

    [Fact]
    public void Blank_reasons_are_ignored()
    {
        var (total, groups) = DenialRules.Build([D(1, "  ", 2), D(2, "CO-97 Included in another service", 3)], From, To);
        Assert.Equal(1, total);
        Assert.Single(groups);
    }

    [Fact]
    public void Biggest_group_first_and_ties_by_code()
    {
        var (_, groups) = DenialRules.Build(
            [D(1, "CO-97", 2), D(2, "CO-50", 3), D(3, "CO-16", 4), D(4, "CO-16", 5)], From, To);

        Assert.Equal(new[] { "CO-16", "CO-50", "CO-97" }, groups.Select(g => g.Code));
    }

    [Fact]
    public void A_group_lists_at_most_ten_claims_in_claim_number_order_but_counts_them_all()
    {
        var many = Enumerable.Range(1, 12).Select(i => D(i, "CO-16", 2)).ToList();
        var (_, groups) = DenialRules.Build(many, From, To);

        Assert.Equal(12, groups[0].Count);
        Assert.Equal(10, groups[0].Claims.Count);
        Assert.Equal("CLM-2026-00001", groups[0].Claims[0].ClaimNumber);
    }
}
