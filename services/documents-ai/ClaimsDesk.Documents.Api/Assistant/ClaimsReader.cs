using System.Net.Http.Headers;
using System.Text.Json;
using ClaimsDesk.Shared.Logging;

namespace ClaimsDesk.Documents.Api.Assistant;

public sealed record ReadResult(bool Ok, int Status, JsonElement Body);

public interface IClaimsReader
{
    Task<ReadResult> GetAsync(string path, CancellationToken ct);
}

public sealed class ClaimsReader(HttpClient http, IHttpContextAccessor context) : IClaimsReader
{
    public async Task<ReadResult> GetAsync(string path, CancellationToken ct)
    {
        var route = path.Split('?')[0];
        var allowed = route.StartsWith("api/claims", StringComparison.Ordinal) || route.StartsWith("api/payers", StringComparison.Ordinal);
        if (!allowed || route.Contains("..") || route.Contains('\\') || route.Contains("//") || route.Contains('%') || route.Contains(':'))
            throw new InvalidOperationException($"The assistant may not read '{path}'.");

        var ctx = context.HttpContext ?? throw new InvalidOperationException("There is no signed-in request to act for.");
        var auth = ctx.Request.Headers.Authorization.ToString();
        if (auth.Length == 0) throw new InvalidOperationException("The request has no sign-in token.");

        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = AuthenticationHeaderValue.Parse(auth);     // act as the signed-in user
        request.Headers.Add(Correlation.Header, ctx.TraceIdentifier);              // keep one id across services

        using var response = await http.SendAsync(request, ct);
        JsonElement body = default;
        try { body = await response.Content.ReadFromJsonAsync<JsonElement>(ct); }
        catch (Exception ex) when (ex is JsonException or NotSupportedException) { /* an empty or non-JSON body */ }
        return new ReadResult(response.IsSuccessStatusCode, (int)response.StatusCode, body);
    }
}
