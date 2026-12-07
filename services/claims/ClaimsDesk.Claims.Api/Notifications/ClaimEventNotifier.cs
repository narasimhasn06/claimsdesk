using ClaimsDesk.Claims.Api.Domain;

namespace ClaimsDesk.Claims.Api.Notifications;

// Tells the Notifications service a claim reached Paid, Partially paid or Denied.
// Carries ids, status and balance only: no name and no phone number leave this service.
public sealed class ClaimEventNotifier(HttpClient http, IConfiguration config, ILogger<ClaimEventNotifier> log)
{
    public async Task SendAsync(InsuranceClaim claim, CancellationToken ct = default)
    {
        var url = config["Messaging:EventsUrl"];
        if (string.IsNullOrWhiteSpace(url)) return;                    // not configured: patient texts are off

        try
        {
            var updated = new DateTimeOffset(DateTime.SpecifyKind(claim.UpdatedAt, DateTimeKind.Utc));
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = JsonContent.Create(new
                {
                    claimId = claim.Id,
                    claimNumber = claim.ClaimNumber,
                    patientId = claim.PatientId,
                    status = claim.Status.ToString(),
                    balanceDue = ClaimRules.PatientBalance(claim),
                    // one key per real change: a retry of this event cannot send a second text
                    eventKey = $"{claim.Id}:{claim.Status}:{updated.ToUnixTimeMilliseconds()}"
                })
            };
            request.Headers.Add("X-Event-Secret", config["Messaging:EventSecret"] ?? "");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            using var response = await http.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode)
                log.LogWarning("Claim event answered {Status}", (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            log.LogWarning("Claim event not delivered: {Reason}", ex.Message);   // a failed text must never block saving a claim
        }
    }
}