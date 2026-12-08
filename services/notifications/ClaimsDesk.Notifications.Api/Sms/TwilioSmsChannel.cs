using Microsoft.Extensions.Options;

namespace ClaimsDesk.Notifications.Api.Sms;

public sealed class TwilioSmsChannel(TwilioSender twilio, IOptions<TwilioOptions> options) : IMessageChannel
{
    public string Name => "sms";

    public Task<SendResult> SendAsync(string toPhone, string text, string statusCallbackUrl, CancellationToken ct) =>
        twilio.SendAsync(options.Value.From, toPhone, text, statusCallbackUrl);
}