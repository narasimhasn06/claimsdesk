namespace ClaimsDesk.Claims.Api.Notifications;

// Tells n8n a claim was denied. Carries ids and the denial reason only: no patient data leaves the system.
public sealed class DenialNotifier(HttpClient http, IConfiguration config, ILogger<DenialNotifier> log)
{
    public async Task SendAsync(int claimId, string claimNumber, string payer, string? reason, CancellationToken ct = default)
    {
        var url = config["Alerts:DenialWebhookUrl"];
        if (string.IsNullOrWhiteSpace(url)) return;                    // not configured: denial alerts are off

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = JsonContent.Create(new
                {
                    @event = "claim.denied",
                    claimId,
                    claimNumber,
                    payer,
                    reason,
                    link = $"{config["Alerts:BaseUrl"]?.TrimEnd('/')}/claims/{claimId}"
                })
            };
            request.Headers.Add("X-Webhook-Secret", config["Alerts:WebhookSecret"] ?? "");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            using var response = await http.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode)
                log.LogWarning("Denial webhook answered {Status}", (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            log.LogWarning("Denial webhook not delivered: {Reason}", ex.Message);   // an alert must never block saving a claim
        }
    }
}