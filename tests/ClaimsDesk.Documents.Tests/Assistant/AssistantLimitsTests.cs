using ClaimsDesk.Documents.Api.Assistant;

namespace ClaimsDesk.Documents.Tests.Assistant;

public class AssistantLimitsTests
{
    private static readonly AssistantOptions Defaults = new();    // 40 a day per person, 20 for the demo account

    [Theory]
    [InlineData("demo@summitbilling.test", true)]
    [InlineData(" DEMO@SummitBilling.test ", true)]
    [InlineData("viewer@summitbilling.test", false)]
    [InlineData(null, false)]
    public void Only_the_demo_account_counts_as_demo(string? email, bool expected) =>
        Assert.Equal(expected, AssistantPolicy.IsDemo(email, Defaults));

    [Fact]
    public void The_demo_account_gets_the_smaller_daily_cap()
    {
        Assert.Equal(20, AssistantPolicy.DailyLimit("demo@summitbilling.test", Defaults));
        Assert.Equal(40, AssistantPolicy.DailyLimit("biller@summitbilling.test", Defaults));
    }

    [Fact]
    public void An_empty_demo_email_turns_the_demo_rules_off()
    {
        var o = new AssistantOptions { DemoEmail = "" };
        Assert.False(AssistantPolicy.IsDemo("demo@summitbilling.test", o));
        Assert.Equal(40, AssistantPolicy.DailyLimit("demo@summitbilling.test", o));
    }
}
