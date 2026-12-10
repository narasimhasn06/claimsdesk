using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using ClaimsDesk.Shared.Text;
using Microsoft.Extensions.AI;

namespace ClaimsDesk.Documents.Api.Assistant;

/// <summary>What the tools looked up while answering one question: which tools ran, which claims they returned.</summary>
public sealed class ToolTrace
{
    private readonly List<string> _tools = [];
    private readonly Dictionary<string, int> _claims = new(StringComparer.OrdinalIgnoreCase);

    public int Calls => _tools.Count;
    public IReadOnlyList<string> Tools => _tools;
    public IReadOnlyDictionary<string, int> Claims => _claims;      // claim number -> claim id

    public void Called(string tool) => _tools.Add(tool);

    public void Saw(string claimNumber, int claimId)
    {
        if (claimNumber.Length > 0) _claims[claimNumber.ToUpperInvariant()] = claimId;
    }
}

public sealed class AssistantTools(IClaimsReader claims, ToolTrace trace)
{
    public const int MaxRows = 10;
    private static readonly string[] Statuses = ["Submitted", "InReview", "Paid", "PartiallyPaid", "Denied"];
    private List<(int Id, string Name)>? _payers;

    public IList<AITool> AsTools() =>
    [
        Make(nameof(SearchClaims), "search_claims",
            "List claims, newest date of service first, filtered by status, payer, dates of service or part of a claim number. Use it with no filters for the most recent or latest claims. Returns the total and at most 10 claims."),
        Make(nameof(GetClaim), "get_claim",
            "Details of ONE claim by its full claim number: status, amounts, patient balance, procedure codes and status history. Patient identity is never included."),
        Make(nameof(ClaimsSummary), "claims_summary",
            "Overall totals: claims by status, total billed and paid, billed and paid per payer, and the top denial reasons of all time."),
        Make(nameof(DenialReasons), "denial_reasons",
            "Top denial reasons for claims denied in a date range (default: this month so far), with the claims behind each reason."),
        Make(nameof(Reconciliation), "reconciliation",
            "Billed versus collected for all claims, plus the claims where the patient still owes money or the numbers do not add up."),
        Make(nameof(Collections), "collections",
            "Money collected from insurers and from patients over the last 7 to 90 days: totals, per payer and the best days.")
    ];

    private AITool Make(string method, string name, string description) =>
        AIFunctionFactory.Create(typeof(AssistantTools).GetMethod(method)!, this,
            new AIFunctionFactoryOptions { Name = name, Description = description });

    // ---- the tools ----

    public async Task<object> SearchClaims(
        [Description("One of Submitted, InReview, Paid, PartiallyPaid, Denied. Leave empty for any status.")] string? status = null,
        [Description("Payer name or part of it, for example Aetna. Leave empty for all payers.")] string? payer = null,
        [Description("Earliest date of service, yyyy-MM-dd.")] string? fromDate = null,
        [Description("Latest date of service, yyyy-MM-dd.")] string? toDate = null,
        [Description("Full or partial claim number, for example CLM-2026-00012.")] string? claimNumber = null,
        CancellationToken ct = default)
    {
        trace.Called("search_claims");
        var q = new List<(string Key, string Value)>();

        if (!string.IsNullOrWhiteSpace(status))
        {
            var s = StatusFrom(status);
            if (s is null) return Fail("Unknown status. Use Submitted, InReview, Paid, PartiallyPaid or Denied.");
            q.Add(("status", s));
        }
        if (!string.IsNullOrWhiteSpace(payer))
        {
            var p = await FindPayerAsync(payer, ct);
            if (p is null) return Fail("No payer matches that name. Call claims_summary to see the payer names.");
            q.Add(("payerId", p.Value.Id.ToString(CultureInfo.InvariantCulture)));
        }
        if (!TryDate(fromDate, "from", q, out var error) || !TryDate(toDate, "to", q, out error)) return Fail(error!);
        if (!string.IsNullOrWhiteSpace(claimNumber)) q.Add(("search", AssistantPolicy.Clean(claimNumber, 30)));
        q.Add(("pageSize", MaxRows.ToString(CultureInfo.InvariantCulture)));

        var r = await claims.GetAsync(Url("api/claims", q), ct);
        if (!r.Ok) return Fail(Problem(r));

        var rows = new List<object>();
        foreach (var c in Items(r.Body, "items"))
        {
            var number = Str(c, "claimNumber");
            trace.Saw(number, Int(c, "id"));
            rows.Add(new
            {
                claimNumber = number,
                status = StatusText.Label(Str(c, "status")),
                dateOfService = Str(c, "dateOfService"),
                billed = Dec(c, "billedAmount"),
                paid = DecOrNull(c, "paidAmount"),
                payer = Str(c, "payer")
            });
        }
        return new { total = Int(r.Body, "total"), showing = rows.Count, claims = rows };
    }

    public async Task<object> GetClaim(
        [Description("The full claim number, for example CLM-2026-00012.")] string claimNumber,
        CancellationToken ct = default)
    {
        trace.Called("get_claim");
        var number = (claimNumber ?? "").Trim().ToUpperInvariant();
        if (!AssistantPolicy.IsClaimNumber(number)) return Fail("Give the full claim number, like CLM-2026-00012.");

        var found = await claims.GetAsync(Url("api/claims", [("search", number), ("pageSize", "5")]), ct);
        if (!found.Ok) return Fail(Problem(found));
        var match = Items(found.Body, "items")
            .FirstOrDefault(c => Str(c, "claimNumber").Equals(number, StringComparison.OrdinalIgnoreCase));
        if (match.ValueKind == JsonValueKind.Undefined) return Fail($"There is no claim {number}.");

        var id = Int(match, "id");
        var r = await claims.GetAsync($"api/claims/{id}", ct);
        if (!r.Ok) return Fail(Problem(r));
        var c = r.Body;
        trace.Saw(number, id);

        // Left out on purpose: the patient block, diagnosis codes, who changed the status and the notes.
        return new
        {
            claimNumber = number,
            status = StatusText.Label(Str(c, "status")),
            dateOfService = Str(c, "dateOfService"),
            payer = Str(c, "payer"),
            billed = Dec(c, "billedAmount"),
            allowed = DecOrNull(c, "allowedAmount"),
            insurerPaid = DecOrNull(c, "paidAmount"),
            patientPaid = Dec(c, "patientPaidAmount"),
            patientBalance = DecOrNull(c, "patientBalance"),
            denialReason = AssistantPolicy.Clean(Str(c, "denialReason")),
            procedures = Items(c, "lines")
                .Select(l => new { code = Str(l, "cptCode"), units = Int(l, "units"), chargePerUnit = Dec(l, "chargeAmount") })
                .ToList(),
            history = Items(c, "history")
                .Select(h => new { status = StatusText.Label(Str(h, "toStatus")), on = Str(h, "changedAt") })
                .ToList()
        };
    }

    public async Task<object> ClaimsSummary(CancellationToken ct = default)
    {
        trace.Called("claims_summary");
        var r = await claims.GetAsync("api/claims/summary", ct);
        if (!r.Ok) return Fail(Problem(r));
        var b = r.Body;
        return new
        {
            totalClaims = Int(b, "total"),
            totalBilled = Dec(b, "billed"),
            totalPaidByInsurers = Dec(b, "paid"),
            byStatus = Items(b, "byStatus").Select(s => new { status = StatusText.Label(Str(s, "status")), count = Int(s, "count") }).ToList(),
            byPayer = Items(b, "byPayer")
                .Select(p => new { payer = Str(p, "payer"), billed = Dec(p, "billed"), paid = Dec(p, "paid") }).ToList(),
            topDenialReasonsAllTime = Items(b, "denialReasons")
                .Select(d => new { reason = AssistantPolicy.Clean(Str(d, "reason")), count = Int(d, "count") }).ToList()
        };
    }

    public async Task<object> DenialReasons(
        [Description("First day, yyyy-MM-dd. Leave empty for the first day of this month.")] string? fromDate = null,
        [Description("Last day, yyyy-MM-dd. Leave empty for today.")] string? toDate = null,
        CancellationToken ct = default)
    {
        trace.Called("denial_reasons");
        var q = new List<(string Key, string Value)>();
        if (!TryDate(fromDate, "from", q, out var error) || !TryDate(toDate, "to", q, out error)) return Fail(error!);

        var r = await claims.GetAsync(Url("api/claims/reports/denials", q), ct);
        if (!r.Ok) return Fail(Problem(r));

        var reasons = new List<object>();
        foreach (var g in Items(r.Body, "reasons"))
        {
            var numbers = new List<string>();
            foreach (var c in Items(g, "claims"))
            {
                var n = Str(c, "claimNumber");
                trace.Saw(n, Int(c, "id"));
                numbers.Add(n);
            }
            reasons.Add(new
            {
                code = Str(g, "code"),
                reason = AssistantPolicy.Clean(Str(g, "reason")),
                count = Int(g, "count"),
                claims = numbers
            });
        }
        return new { fromDate = Str(r.Body, "from"), toDate = Str(r.Body, "to"), totalDenied = Int(r.Body, "total"), reasons };
    }

    public async Task<object> Reconciliation(CancellationToken ct = default)
    {
        trace.Called("reconciliation");
        var r = await claims.GetAsync("api/claims/reports/reconciliation", ct);
        if (!r.Ok) return Fail(Problem(r));

        var t = r.Body.ValueKind == JsonValueKind.Object && r.Body.TryGetProperty("totals", out var totals) ? totals : default;
        var attention = Items(r.Body, "rows").Where(x => Str(x, "state") is "Check" or "Patient owes").ToList();
        var shown = new List<object>();
        foreach (var x in attention.Take(MaxRows))
        {
            var number = Str(x, "claimNumber");
            trace.Saw(number, Int(x, "claimId"));
            shown.Add(new
            {
                claimNumber = number,
                payer = Str(x, "payer"),
                status = StatusText.Label(Str(x, "status")),
                state = Str(x, "state"),
                billed = Dec(x, "billed"),
                openBalance = Dec(x, "openBalance"),
                difference = Dec(x, "difference")
            });
        }
        return new
        {
            claims = Int(t, "claims"),
            billed = Dec(t, "billed"),
            collected = Dec(t, "collected"),
            insurerPaid = Dec(t, "insurerPaid"),
            patientPaid = Dec(t, "patientPaid"),
            openPatientBalance = Dec(t, "openBalance"),
            claimsNeedingCheck = Int(t, "checks"),
            claimsNeedingAttention = attention.Count,
            showing = shown.Count,
            attention = shown
        };
    }

    public async Task<object> Collections(
        [Description("How many days back, 7 to 90. Default 30.")] int days = 30,
        CancellationToken ct = default)
    {
        trace.Called("collections");
        var n = Math.Clamp(days, 7, 90);
        var r = await claims.GetAsync($"api/claims/reports/collections?days={n}", ct);
        if (!r.Ok) return Fail(Problem(r));

        var best = Items(r.Body, "perDay")
            .Select(d => new { day = Str(d, "day"), insurer = Dec(d, "insurer"), patient = Dec(d, "patient") })
            .OrderByDescending(d => d.insurer + d.patient)
            .Take(3)
            .ToList();
        return new
        {
            days = n,
            collectedFromInsurers = Dec(r.Body, "totalInsurer"),
            collectedFromPatients = Dec(r.Body, "totalPatient"),
            byPayer = Items(r.Body, "byPayer")
                .Select(p => new { payer = Str(p, "payer"), insurer = Dec(p, "insurer"), patient = Dec(p, "patient") }).ToList(),
            bestDays = best
        };
    }

    // ---- helpers ----

    private static object Fail(string message) => new { error = message };

    private static string Problem(ReadResult r) => r.Status switch
    {
        401 => "The sign-in has expired.",
        403 => "This person doesn't have access to that.",
        404 => "Not found.",
        _ => $"The claims service answered {r.Status}."
    };

    private static string Url(string path, IEnumerable<(string Key, string Value)> query)
    {
        var q = string.Join("&", query.Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value)}"));
        return q.Length == 0 ? path : $"{path}?{q}";
    }

    private static string? StatusFrom(string value)
    {
        var letters = new string(value.Where(char.IsLetter).ToArray());      // "In review", "partially_paid" work too
        if (letters.Equals("PartlyPaid", StringComparison.OrdinalIgnoreCase)) letters = "PartiallyPaid";   // the label the tools now return
        return Statuses.FirstOrDefault(s => s.Equals(letters, StringComparison.OrdinalIgnoreCase));
    }

    private static bool TryDate(string? value, string label, List<(string Key, string Value)> q, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(value)) return true;
        if (!DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            error = $"The {label} date must look like 2026-12-01.";
            return false;
        }
        q.Add((label, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        return true;
    }

    private async Task<(int Id, string Name)?> FindPayerAsync(string text, CancellationToken ct)
    {
        if (_payers is null)
        {
            _payers = [];
            var r = await claims.GetAsync("api/payers", ct);
            if (r.Ok && r.Body.ValueKind == JsonValueKind.Array)
                foreach (var p in r.Body.EnumerateArray()) _payers.Add((Int(p, "id"), Str(p, "name")));
        }
        var wanted = text.Trim();
        var hit = _payers.FirstOrDefault(p => p.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase));
        if (hit.Id == 0) hit = _payers.FirstOrDefault(p => p.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase));
        if (hit.Id == 0) return null;
        return hit;
    }

    private static List<JsonElement> Items(JsonElement e, string name)
    {
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array)
            return v.EnumerateArray().ToList();
        return [];
    }

    private static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? "" : "";

    private static decimal? DecOrNull(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetDecimal() : null;

    private static decimal Dec(JsonElement e, string name) => DecOrNull(e, name) ?? 0m;

    private static int Int(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetInt32() : 0;
}
