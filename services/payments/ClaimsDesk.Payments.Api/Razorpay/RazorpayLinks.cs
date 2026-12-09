using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace ClaimsDesk.Payments.Api.Razorpay;

public sealed record NewLink(long AmountMinor, string Currency, string ReferenceId, string Description, string? CallbackUrl = null);
public sealed record LinkResult(bool Ok, string? Id, string? ShortUrl, string? Error);

public interface IRazorpayLinks
{
    Task<LinkResult> CreateAsync(NewLink link, CancellationToken ct);
}

public sealed class RazorpayLinks : IRazorpayLinks
{
    private readonly HttpClient http;
    private readonly ILogger<RazorpayLinks> log;
    private readonly bool configured;

    public RazorpayLinks(HttpClient http, IOptions<RazorpayOptions> options, ILogger<RazorpayLinks> log)
    {
        this.http = http;
        this.log = log;
        var o = options.Value;
        configured = !string.IsNullOrWhiteSpace(o.KeyId) && !string.IsNullOrWhiteSpace(o.KeySecret);
        http.BaseAddress = new Uri("https://api.razorpay.com/");
        http.Timeout = TimeSpan.FromSeconds(15);
        var token = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{o.KeyId}:{o.KeySecret}"));
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);
    }

    public async Task<LinkResult> CreateAsync(NewLink link, CancellationToken ct)
    {
        if (!configured) return new(false, null, null, "not-configured");
        var body = new Dictionary<string, object>
        {
            ["amount"] = link.AmountMinor,
            ["currency"] = link.Currency,
            ["accept_partial"] = false,
            ["reference_id"] = link.ReferenceId,
            ["description"] = link.Description,
            ["reminder_enable"] = false,
            ["notify"] = new { sms = false, email = false }       // we send the message ourselves
        };
        if (!string.IsNullOrWhiteSpace(link.CallbackUrl))
        {
            body["callback_url"] = link.CallbackUrl;
            body["callback_method"] = "get";                      // Razorpay requires "get" whenever callback_url is set
        }
        try
        {
            using var res = await http.PostAsJsonAsync("v1/payment_links", body, ct);
            var json = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode)
            {
                var (code, description) = ReadError(json);
                log.LogWarning("Razorpay refused a payment link: HTTP {Status}, {Code}, {Description}",
                    (int)res.StatusCode, code, description);   // no keys, no patient data in these
                return new(false, null, null, code);
            }
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            return new(true, root.GetProperty("id").GetString(), root.GetProperty("short_url").GetString(), null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            log.LogWarning("Razorpay request failed: {Type}", ex.GetType().Name);
            return new(false, null, null, "unreachable");
        }
    }

    // Razorpay errors look like { "error": { "code": "...", "description": "..." } }.
    private static (string Code, string Description) ReadError(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            var e = d.RootElement.GetProperty("error");
            return (e.GetProperty("code").GetString() ?? "error", e.GetProperty("description").GetString() ?? "");
        }
        catch { return ("error", ""); }
    }
}
