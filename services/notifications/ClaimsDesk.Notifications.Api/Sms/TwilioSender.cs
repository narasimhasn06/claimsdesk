using Microsoft.Extensions.Options;
using Twilio;
using Twilio.Exceptions;
using Twilio.Rest.Api.V2010.Account;
using Twilio.Types;

namespace ClaimsDesk.Notifications.Api.Sms;

public sealed class TwilioSender
{
    private readonly TwilioOptions _o;
    private readonly ILogger<TwilioSender> _log;

    public TwilioSender(IOptions<TwilioOptions> options, ILogger<TwilioSender> log)
    {
        _o = options.Value;
        _log = log;
        if (Configured) TwilioClient.Init(_o.AccountSid, _o.AuthToken);
    }

    private bool Configured => !string.IsNullOrWhiteSpace(_o.AccountSid) && !string.IsNullOrWhiteSpace(_o.AuthToken);

    public async Task<SendResult> SendAsync(string from, string to, string text, string statusCallbackUrl)
    {
        if (!Configured || string.IsNullOrWhiteSpace(from)) return new SendResult(false, null, "not-configured");
        try
        {
            var callback = Uri.TryCreate(statusCallbackUrl, UriKind.Absolute, out var u) ? u : null;
            var m = await MessageResource.CreateAsync(
                to: new PhoneNumber(to),
                from: new PhoneNumber(from),
                body: text,
                statusCallback: callback);
            _log.LogInformation("Message accepted by Twilio: {Sid}", m.Sid);          // SID only, never the number or the text
            return new SendResult(true, m.Sid, null);
        }
        catch (ApiException ex)
        {
            _log.LogWarning("Message rejected by Twilio: code {Code}", ex.Code);
            return new SendResult(false, null, ex.Code.ToString());
        }
    }
}
