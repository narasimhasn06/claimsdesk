namespace ClaimsDesk.Notifications.Api.Sms;

public sealed class TwilioOptions
{
    public string AccountSid { get; set; } = "";
    public string AuthToken { get; set; } = "";
    public string From { get; set; } = "";
    public string PublicBaseUrl { get; set; } = "";   // exact public address of the API, no trailing slash
}

public sealed class MessagingOptions
{
    public string EventSecret { get; set; } = "";     // shared with the Claims service
}