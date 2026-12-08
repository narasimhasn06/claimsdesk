using ClaimsDesk.Notifications.Api.Sms;
using Xunit;

public class SmsRulesTests
{
    [Theory]
    [InlineData("+919876543210", true)]
    [InlineData("+14155550123", true)]
    [InlineData("9876543210", false)]
    [InlineData("+0123", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Phone_validation(string? phone, bool expected) => Assert.Equal(expected, SmsRules.IsValidPhone(phone));

    [Theory]
    [InlineData("STOP")]
    [InlineData("stop")]
    [InlineData("  Stop  ")]
    [InlineData("UNSUBSCRIBE")]
    public void Stop_words_are_recognised(string body) => Assert.True(SmsRules.IsStop(body));

    [Theory]
    [InlineData("stopping")]
    [InlineData("please stop")]
    [InlineData(null)]
    public void Other_text_is_not_stop(string? body) => Assert.False(SmsRules.IsStop(body));

    [Theory]
    [InlineData("START")]
    [InlineData("yes")]
    [InlineData(" Unstop ")]
    public void Start_words_are_recognised(string body) => Assert.True(SmsRules.IsStart(body));

    [Fact]
    public void Partly_paid_message_shows_last_four_and_amount()
    {
        var text = SmsRules.Render("ClaimPartiallyPaid", "CLM-2026-0042", 45m)!;
        Assert.Contains("ending 0042", text);
        Assert.Contains("$45.00", text);
    }

    [Fact]
    public void Large_amounts_use_thousands_separators() =>
        Assert.Contains("$1,234.50", SmsRules.Render("ClaimPartiallyPaid", "CLM-2026-0042", 1234.5m));

    [Fact]
    public void Paid_with_nothing_owed_says_so() =>
        Assert.Contains("paid in full", SmsRules.Render("ClaimPaid", "CLM-2026-0042", 0m));

    [Fact]
    public void Paid_with_a_balance_shows_it() =>
        Assert.Contains("You owe $45.00", SmsRules.Render("ClaimPaid", "CLM-2026-0042", 45m));

    [Fact]
    public void Denied_message_has_no_amount()
    {
        var text = SmsRules.Render("ClaimDenied", "CLM-2026-0042", null)!;
        Assert.Contains("not covered", text);
        Assert.DoesNotContain("$", text);
    }

    [Fact]
    public void Unknown_kind_renders_nothing() => Assert.Null(SmsRules.Render("Surprise", "CLM-2026-0042", 1m));

    [Theory]
    [InlineData("whatsapp:+919876543210", "+919876543210")]
    [InlineData("WhatsApp:+919876543210", "+919876543210")]
    [InlineData(" whatsapp: +14155550123 ", "+14155550123")]
    [InlineData("+919876543210", "+919876543210")]
    public void The_whatsapp_prefix_is_removed(string input, string expected) =>
        Assert.Equal(expected, SmsRules.NormalizeAddress(input));

    [Fact]
    public void The_whatsapp_prefix_is_added_once()
    {
        Assert.Equal("whatsapp:+14155238886", SmsRules.WhatsAppAddress("+14155238886"));
        Assert.Equal("whatsapp:+14155238886", SmsRules.WhatsAppAddress("whatsapp:+14155238886"));
    }

        [Fact]
    public void Payment_link_text_has_the_last_four_the_amount_and_the_url()
    {
        var text = SmsRules.Render("PaymentLink", "CLM-2026-0042", 45m, "https://rzp.io/rzp/abc")!;
        Assert.Contains("0042", text);
        Assert.Contains("$45.00", text);
        Assert.Contains("https://rzp.io/rzp/abc", text);
    }

    [Fact]
    public void Payment_link_without_a_url_renders_nothing() =>
        Assert.Null(SmsRules.Render("PaymentLink", "CLM-2026-0042", 45m));

    [Theory]
    [InlineData("https://rzp.io/rzp/abc", true)]
    [InlineData("http://rzp.io/rzp/abc", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Pay_url_safety(string? url, bool ok) => Assert.Equal(ok, SmsRules.IsSafePayUrl(url));

    [Fact]
    public void A_300_character_pay_url_is_refused() =>
        Assert.False(SmsRules.IsSafePayUrl("https://rzp.io/" + new string('a', 285)));
}