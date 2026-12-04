using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace ClaimsDesk.Notifications.Api.Alerts;

public sealed record MailAttachment(string FileName, byte[] Content, string ContentType);

public sealed class MailSender(IOptions<SmtpOptions> options)
{
    public Task SendAsync(IEnumerable<string> to, string subject, string body, CancellationToken ct) =>
        SendAsync(to, subject, body, [], ct);

    public async Task SendAsync(IEnumerable<string> to, string subject, string body,
        IReadOnlyCollection<MailAttachment> attachments, CancellationToken ct)
    {
        var o = options.Value;
        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(o.From));
        foreach (var address in to) message.To.Add(MailboxAddress.Parse(address));
        message.Subject = subject;

        var builder = new BodyBuilder { TextBody = body };
        foreach (var a in attachments) builder.Attachments.Add(a.FileName, a.Content, ContentType.Parse(a.ContentType));
        message.Body = builder.ToMessageBody();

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