using Microsoft.Extensions.Options;
using Twilio;
using Twilio.Exceptions;
using Twilio.Rest.Api.V2010.Account;
using Twilio.Types;

namespace ClaimsDesk.Notifications.Api.Sms;

public sealed class TwilioSmsChannel : IMessageChannel
{
    private readonly TwilioOptions _o;
    private readonly ILogger<TwilioSmsChannel> _log;
    private readonly bool _configured;

    public TwilioSmsChannel(IOptions<TwilioOptions> options, ILogger<TwilioSmsChannel> log)
    {
        _o = options.Value;
        _log = log;
        _configured = !string.IsNullOrWhiteSpace(_o.AccountSid) && !string.IsNullOrWhiteSpace(_o.AuthToken)
                      && !string.IsNullOrWhiteSpace(_o.From);
        if (_configured) TwilioClient.Init(_o.AccountSid, _o.AuthToken);
    }

    public string Name => "sms";

    public async Task<SendResult> SendAsync(string toPhone, string text, string statusCallbackUrl, CancellationToken ct)
    {
        if (!_configured) return new SendResult(false, null, "not-configured");
        try
        {
            var callback = Uri.TryCreate(statusCallbackUrl, UriKind.Absolute, out var u) ? u : null;
            var m = await MessageResource.CreateAsync(
                to: new PhoneNumber(toPhone),
                from: new PhoneNumber(_o.From),
                body: text,
                statusCallback: callback);
            _log.LogInformation("SMS accepted by Twilio: {Sid}", m.Sid);          // SID only, never the number or the text
            return new SendResult(true, m.Sid, null);
        }
        catch (ApiException ex)
        {
            _log.LogWarning("SMS rejected by Twilio: code {Code}", ex.Code);
            return new SendResult(false, null, ex.Code.ToString());
        }
    }
}