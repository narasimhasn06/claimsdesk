using ClaimsDesk.Shared.Text;

namespace ClaimsDesk.Tests;

public sealed class StatusTextTests
{
    [Theory]
    [InlineData("InReview", "In review")]
    [InlineData("PartiallyPaid", "Partly paid")]
    [InlineData("NeedsReview", "Needs review")]
    [InlineData("Paid", "Paid")]
    [InlineData("SomethingNew", "SomethingNew")]
    public void Labels_match_the_web_app(string raw, string expected) =>
        Assert.Equal(expected, StatusText.Label(raw));

    [Fact]
    public void Null_gives_an_empty_label() => Assert.Equal("", StatusText.Label((string?)null));
}
