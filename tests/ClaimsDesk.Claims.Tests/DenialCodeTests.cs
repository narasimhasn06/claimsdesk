using ClaimsDesk.Claims.Api.Domain;

namespace ClaimsDesk.Claims.Tests;

public class DenialCodeTests
{
    [Theory]
    [InlineData("CO-16 Missing information", "CO-16")]
    [InlineData("CO-16", "CO-16")]
    [InlineData("co 16", "CO-16")]
    [InlineData("  PR-1 Deductible", "PR-1")]
    [InlineData("CO-50 Not medically necessary", "CO-50")]
    public void Different_wordings_of_one_code_give_the_same_code(string reason, string expected) =>
        Assert.Equal(expected, ClaimRules.DenialCode(reason));

    [Fact]
    public void A_reason_without_a_code_falls_back_to_its_first_word() =>
        Assert.Equal("BUNDLED", ClaimRules.DenialCode("bundled service"));
}
