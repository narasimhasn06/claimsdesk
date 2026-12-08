using System.Net.Http.Json;
using ClaimsDesk.Payments.Api.Razorpay;
using Microsoft.Extensions.Options;

namespace ClaimsDesk.Payments.Api.Clients;

public interface IPaymentNotifier
{
    Task SendLinkAsync(ClaimBalance claim, string payUrl, Guid linkId, CancellationToken ct);
}

public sealed class PaymentNotifier(HttpClient http, IOptions<MessagingOptions> options, ILogger<PaymentNotifier> log)
    : IPaymentNotifier
{
    public async Task SendLinkAsync(ClaimBalance claim, string payUrl, Guid linkId, CancellationToken ct)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.EventsUrl)) return;
        try
        {
            http.Timeout = TimeSpan.FromSeconds(5);
            using var req = new HttpRequestMessage(HttpMethod.Post, o.EventsUrl)
            {
                Content = JsonContent.Create(new
                {
                    claimId = claim.ClaimId, claimNumber = claim.ClaimNumber, patientId = claim.PatientId,
                    status = "PaymentLink", balanceDue = claim.BalanceDue, payUrl,
                    eventKey = $"link:{linkId}"
                })
            };
            req.Headers.Add("X-Event-Secret", o.EventSecret);
            using var res = await http.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode)
                log.LogWarning("The payment link message was refused: HTTP {Status}", (int)res.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            log.LogWarning("The payment link message could not be sent: {Type}", ex.GetType().Name);
        }
    }
}