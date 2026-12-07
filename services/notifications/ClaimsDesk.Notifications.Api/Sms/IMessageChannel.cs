namespace ClaimsDesk.Notifications.Api.Sms;

public sealed record SendResult(bool Ok, string? ProviderId, string? ErrorCode);

public interface IMessageChannel
{
    string Name { get; }                                   // "sms"; Day 9 adds "whatsapp"
    Task<SendResult> SendAsync(string toPhone, string text, string statusCallbackUrl, CancellationToken ct);
}