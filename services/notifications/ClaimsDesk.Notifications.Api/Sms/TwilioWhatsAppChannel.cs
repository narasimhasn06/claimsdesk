using Microsoft.Extensions.Options;

namespace ClaimsDesk.Notifications.Api.Sms;

public sealed class TwilioWhatsAppChannel(TwilioSender twilio, IOptions<TwilioOptions> options) : IMessageChannel
{
    public string Name => "whatsapp";

    public Task<SendResult> SendAsync(string toPhone, string text, string statusCallbackUrl, CancellationToken ct)
    {
        var from = options.Value.WhatsAppFrom;
        return twilio.SendAsync(
            string.IsNullOrWhiteSpace(from) ? "" : SmsRules.WhatsAppAddress(from),
            SmsRules.WhatsAppAddress(toPhone),
            text, statusCallbackUrl);
    }
}