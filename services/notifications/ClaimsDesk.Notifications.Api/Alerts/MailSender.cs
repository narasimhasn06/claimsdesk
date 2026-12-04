using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using MailKit;

namespace ClaimsDesk.Notifications.Api.Alerts;

public sealed class MailSender(IOptions<SmtpOptions> options)
{
    public async Task SendAsync(IEnumerable<string> to, string subject, string body, CancellationToken ct)
    {
        var o = options.Value;
        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(o.From));
        foreach (var address in to) message.To.Add(MailboxAddress.Parse(address));
        message.Subject = subject;
        message.Body = new TextPart("plain") { Text = body };

        var security = Enum.TryParse<SecureSocketOptions>(o.Security, ignoreCase: true, out var parsed)
            ? parsed
            : SecureSocketOptions.StartTls;
        using var smtp = new SmtpClient();
        await smtp.ConnectAsync(o.Host, o.Port, security, ct);
        if (!string.IsNullOrEmpty(o.User)) await smtp.AuthenticateAsync(o.User, o.Password, ct);
        await smtp.SendAsync(FormatOptions.Default, message, ct);
        await smtp.DisconnectAsync(true, ct);
    }
}