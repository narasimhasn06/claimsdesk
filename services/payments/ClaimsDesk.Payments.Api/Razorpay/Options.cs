namespace ClaimsDesk.Payments.Api.Razorpay;

public sealed class RazorpayOptions
{
    public string KeyId { get; set; } = "";
    public string KeySecret { get; set; } = "";
    public string WebhookSecret { get; set; } = "";
    public string Currency { get; set; } = "USD";     // USD or INR, see Step 1.3
    public string CallbackUrl { get; set; } = "";     // where Razorpay sends the patient after paying; empty = no redirect
}

public sealed class InternalOptions                  // shared with the Claims service
{
    public string Secret { get; set; } = "";
    public string ClaimsUrl { get; set; } = "http://localhost:8081/";   // must end with a slash
}

public sealed class MessagingOptions                 // the same two settings the Claims service uses for events
{
    public string EventsUrl { get; set; } = "http://localhost:8083/internal/claim-events";
    public string EventSecret { get; set; } = "";
}