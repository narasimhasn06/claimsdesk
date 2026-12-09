using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Web;
using ClaimsDesk.Documents.Api.Assistant;
using Microsoft.Extensions.AI;

namespace ClaimsDesk.Documents.Tests.Assistant;

/// <summary>A model that does exactly what the test says. Items are ChatMessage (a reply) or Exception (a failure).</summary>
public sealed class ScriptedChat(params object[] script) : IChatClient
{
    private readonly Queue<object> _script = new(script);
    public List<List<ChatMessage>> Received { get; } = [];

    public static ChatMessage Call(string tool, Dictionary<string, object?>? args = null) =>
        new(ChatRole.Assistant, [new FunctionCallContent(Guid.NewGuid().ToString("N"), tool, args ?? new())]);

    public static ChatMessage Say(string text) => new(ChatRole.Assistant, text);

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default)
    {
        Received.Add(messages.ToList());
        if (_script.Count == 0) throw new InvalidOperationException("The script ran out: the service asked the model one time too many.");
        return _script.Dequeue() switch
        {
            Exception ex => throw ex,
            ChatMessage m => Task.FromResult(new ChatResponse(m)),
            _ => throw new InvalidOperationException("A script item must be a ChatMessage or an Exception.")
        };
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken ct = default)
    {
        await Task.CompletedTask;
        throw new NotSupportedException();
#pragma warning disable CS0162   // an async iterator needs a yield, even though this one never runs
        yield break;
#pragma warning restore CS0162
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;
    public void Dispose() { }
}

/// <summary>Twelve claims across three payers. Patient names, diagnosis codes and staff notes are unique strings so a test can prove they never reach the model.</summary>
public sealed class FixtureClaims : IClaimsReader
{
    public static readonly DateOnly Today = new(2026, 12, 9);
    public List<string> Requests { get; } = [];

    private static readonly string[] Payers = ["Aetna", "Blue Cross", "Cigna"];

    private sealed record Row(int Id, string Status, string Payer, int PayerId, decimal Billed, decimal? Paid)
    {
        public string Number => $"CLM-2026-{Id:00000}";
    }

    private static readonly List<Row> Rows = Enumerable.Range(1, 12).Select(i =>
    {
        var status = i <= 3 ? "Denied" : i <= 8 ? "Paid" : i <= 10 ? "Submitted" : i == 11 ? "InReview" : "PartiallyPaid";
        var payerId = i % 3 + 1;
        decimal? paid = status == "Paid" ? 100m * i : status == "PartiallyPaid" ? 50m : null;
        return new Row(i, status, Payers[payerId - 1], payerId, 200m * i, paid);
    }).ToList();

    public Task<ReadResult> GetAsync(string path, CancellationToken ct)
    {
        Requests.Add(path);
        var route = path.Split('?')[0];
        var query = path.Contains('?') ? HttpUtility.ParseQueryString(path[(path.IndexOf('?') + 1)..]) : new NameValueCollection();

        object? body = route switch
        {
            "api/payers" => Payers.Select((n, i) => new { id = i + 1, name = n }).ToList(),
            "api/claims" => Search(query),
            "api/claims/summary" => new
            {
                total = Rows.Count,
                billed = Rows.Sum(r => r.Billed),
                paid = Rows.Sum(r => r.Paid ?? 0),
                byStatus = Array.Empty<object>(),
                byPayer = Array.Empty<object>(),
                denialReasons = Array.Empty<object>()
            },
            "api/claims/reports/denials" => Denials(),
            _ when route.StartsWith("api/claims/") && int.TryParse(route["api/claims/".Length..], out var id) => Detail(id),
            _ => null
        };
        if (body is null) return Task.FromResult(new ReadResult(false, 404, default));
        return Task.FromResult(new ReadResult(true, 200, JsonSerializer.SerializeToElement(body)));
    }

    private static object Search(NameValueCollection q)
    {
        IEnumerable<Row> rows = Rows;
        if (q["status"] is { Length: > 0 } s) rows = rows.Where(r => r.Status == s);
        if (q["payerId"] is { Length: > 0 } p) rows = rows.Where(r => r.PayerId == int.Parse(p));
        if (q["search"] is { Length: > 0 } text) rows = rows.Where(r => r.Number.Contains(text, StringComparison.OrdinalIgnoreCase));
        var list = rows.ToList();
        var size = int.TryParse(q["pageSize"], out var n) ? n : 20;
        return new
        {
            total = list.Count,
            items = list.Take(size).Select(r => new
            {
                id = r.Id, claimNumber = r.Number, status = r.Status, dateOfService = "2026-11-12",
                billedAmount = r.Billed, paidAmount = r.Paid, payer = r.Payer
            }).ToList()
        };
    }

    private static object? Detail(int id)
    {
        var r = Rows.FirstOrDefault(x => x.Id == id);
        if (r is null) return null;
        return new
        {
            id = r.Id, claimNumber = r.Number, status = r.Status, dateOfService = "2026-11-12", payer = r.Payer,
            billedAmount = r.Billed, allowedAmount = (decimal?)null, paidAmount = r.Paid, patientPaidAmount = 0m, patientBalance = (decimal?)null,
            denialReason = r.Status == "Denied" ? "CO-97 bundled service" : "",
            patient = new { firstName = $"Zelda{id}", lastName = $"Quimby{id}", dateOfBirth = "1980-01-01" },
            diagnosisCodes = new[] { "ICD-ZZ9" },
            lines = new[] { new { cptCode = "99213", units = 1, chargeAmount = r.Billed } },
            history = new[] { new { toStatus = r.Status, changedAt = "2026-11-13T10:00:00Z", changedBy = "staff.secret", note = "internal note secret" } }
        };
    }

    private static object Denials() => new
    {
        from = "2026-12-01", to = "2026-12-09", total = 3,
        reasons = new[]
        {
            new
            {
                code = "CO-97", reason = "CO-97 bundled service", count = 3,
                claims = Rows.Where(r => r.Status == "Denied").Select(r => new { id = r.Id, claimNumber = r.Number }).ToArray()
            }
        }
    };
}
