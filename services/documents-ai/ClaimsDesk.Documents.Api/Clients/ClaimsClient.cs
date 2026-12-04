using System.Net.Http.Headers;
using System.Text.Json;
using ClaimsDesk.Documents.Api.Extraction;
using ClaimsDesk.Shared.Logging;
using ClaimsDesk.Documents.Api.Intake;

namespace ClaimsDesk.Documents.Api.Clients;

public sealed record ImportResult(bool Ok, int? ClaimId, string? Problem);

public sealed class ClaimsClient(HttpClient http, IHttpContextAccessor context, ServiceTokens tokens)
{
    public async Task<ImportResult> ImportAsync(ExtractedClaim c, Guid documentId, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/claims/import")
        {
            Content = JsonContent.Create(new
            {
                sourceDocumentId = documentId,
                memberId = c.Patient?.MemberId,
                payerName = c.PayerName,
                dateOfService = c.DateOfService,
                status = c.Status,
                lines = (c.Lines ?? []).Select(l => new { cptCode = l.CptCode, icdCodes = l.IcdCodes, units = l.Units, chargeAmount = l.ChargeAmount }),
                allowedAmount = c.AllowedAmount,
                paidAmount = c.PaidAmount,
                denialReason = c.DenialReason
            })
        };
               var ctx = context.HttpContext;
        if (ctx is not null)
        {
            if (ctx.Request.Path.StartsWithSegments("/intake"))
            {
                // email or folder intake: no signed-in person, so act as the intake account
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.IssueForIntake());
            }
            else
            {
                var auth = ctx.Request.Headers.Authorization.ToString();
                if (auth.Length > 0) request.Headers.Authorization = AuthenticationHeaderValue.Parse(auth);   // act as the signed-in user
            }
            request.Headers.Add(Correlation.Header, ctx.TraceIdentifier);   // keep one id across services
        }

        using var response = await http.SendAsync(request, ct);
        if (response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            return new ImportResult(true, body.GetProperty("id").GetInt32(), null);
        }
        return new ImportResult(false, null, $"Claims service: {await ProblemText(response, ct)}");
    }

    private static async Task<string> ProblemText(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var p = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            if (p.TryGetProperty("detail", out var detail) && detail.GetString() is { Length: > 0 } text) return text;
            if (p.TryGetProperty("errors", out var errors))
                return string.Join(" ", errors.EnumerateObject().SelectMany(e => e.Value.EnumerateArray().Select(v => v.GetString())));
            if (p.TryGetProperty("title", out var title)) return title.GetString() ?? "";
        }
        catch (Exception) { /* not a JSON body */ }
        return response.ReasonPhrase ?? "error";
    }
}