using System.Security.Cryptography;
using System.Text;
using ClaimsDesk.Claims.Api.Data;
using ClaimsDesk.Claims.Api.Reports;
using ClaimsDesk.Shared.Audit;
using ClaimsDesk.Shared.Auth;

namespace ClaimsDesk.Claims.Api.Endpoints;

public static class ReportsEndpoints
{
    private const int MaxRows = 500;          // what the Reports screen and the PDF draw from
    private const int MaxExportRows = 5000;   // what the Excel file can hold
    private const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static void MapReportsEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/claims/reports");
        g.MapGet("/reconciliation", ReconciliationReport).RequireAuthorization(Policies.Read);
        g.MapGet("/collections", CollectionsReport).RequireAuthorization(Policies.Read);
        g.MapGet("/denials", DenialsReport).RequireAuthorization(Policies.Read);
        g.MapGet("/export", Export).RequireAuthorization(Policies.Read);

        // For the weekly n8n flow. The gateway has no route to /internal; the key is the guard.
        app.MapGet("/internal/reports/weekly", Weekly).AllowAnonymous();
    }

    private static IResult Bad(string message) => Results.Problem(message, statusCode: StatusCodes.Status400BadRequest);

    private static async Task<IResult> ReconciliationReport(ClaimsDb db, IAuditLog audit,
        DateOnly? from, DateOnly? to, int? payerId)
    {
        if (from is not null && to is not null && ReportFilter.Check(from.Value, to.Value) is { } problem) return Bad(problem);

        var r = await ReportQueries.ReconciliationAsync(db, from, to, payerId, MaxRows);
        await audit.WriteAsync("View", "Report", "reconciliation", $"{r.ClaimCount} claims");
        return Results.Ok(new { r.Totals, r.Rows, Truncated = r.ClaimCount > MaxRows });
    }

    private static async Task<IResult> CollectionsReport(ClaimsDb db, int? days, DateOnly? from, DateOnly? to, int? payerId)
    {
        DateTime since;
        int n;
        if (from is not null || to is not null)
        {
            if (from is null || to is null) return Bad("Give both 'from' and 'to', or neither.");
            if (ReportFilter.Check(from.Value, to.Value) is { } problem) return Bad(problem);
            since = new ReportFilter(from.Value, to.Value, payerId).FromUtc;
            n = to.Value.DayNumber - from.Value.DayNumber + 1;
        }
        else
        {
            n = Math.Clamp(days ?? 30, 7, 90);
            since = DateTime.UtcNow.Date.AddDays(-(n - 1));          // n days including today
        }
        return Results.Ok(await ReportQueries.CollectionsAsync(db, since, n, payerId));
    }

    private static async Task<IResult> DenialsReport(ClaimsDb db, IAuditLog audit, DateOnly? from, DateOnly? to, int? payerId)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var start = from ?? new DateOnly(today.Year, today.Month, 1);     // default: this month so far
        var end = to ?? today;
        if (ReportFilter.Check(start, end) is { } problem) return Bad(problem);

        var d = await ReportQueries.DenialsAsync(db, start, end, payerId);
        await audit.WriteAsync("View", "Report", "denials", $"{start:yyyy-MM-dd} to {end:yyyy-MM-dd}, {d.Total} claims");
        return Results.Ok(d);
    }

    // The same data as the screen, as a file. Default range: the last 30 days.
    private static async Task<IResult> Export(ClaimsDb db, IAuditLog audit, string? format,
        DateOnly? from, DateOnly? to, int? payerId)
    {
        var kind = (format ?? "pdf").ToLowerInvariant();
        if (kind is not ("pdf" or "xlsx")) return Bad("Format must be 'pdf' or 'xlsx'.");

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var start = from ?? today.AddDays(-29);
        var end = to ?? today;
        if (ReportFilter.Check(start, end) is { } problem) return Bad(problem);

        var data = await ReportQueries.LoadAsync(db, new ReportFilter(start, end, payerId),
            kind == "xlsx" ? MaxExportRows : MaxRows, DateTime.UtcNow);
        await audit.WriteAsync("Export", "Report", kind,
            $"{start:yyyy-MM-dd} to {end:yyyy-MM-dd}, {data.Reconciliation.ClaimCount} claims");
        return ToFile(kind, data);
    }

    // The seven days before today, for the Monday e-mail. n8n calls this inside the Docker network.
    private static async Task<IResult> Weekly(HttpRequest req, IConfiguration cfg, ClaimsDb db, IAuditLog audit, string? format)
    {
        var key = cfg["Reports:Key"] ?? "";
        var given = req.Headers["X-Report-Key"].ToString();
        var allowed = key.Length > 0 &&
                      CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(given));
        if (!allowed) return Results.Unauthorized();

        var kind = (format ?? "pdf").ToLowerInvariant();
        if (kind is not ("pdf" or "xlsx")) return Bad("Format must be 'pdf' or 'xlsx'.");

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var filter = new ReportFilter(today.AddDays(-7), today.AddDays(-1), null);
        var data = await ReportQueries.LoadAsync(db, filter, kind == "xlsx" ? MaxExportRows : MaxRows, DateTime.UtcNow);
        await audit.WriteAsync("Export", "Report", kind, $"weekly, {filter.From:yyyy-MM-dd} to {filter.To:yyyy-MM-dd}");
        return ToFile(kind, data);
    }

    private static IResult ToFile(string kind, ReportData data)
    {
        var name = $"claimsdesk-report-{data.Filter.From:yyyy-MM-dd}-to-{data.Filter.To:yyyy-MM-dd}.{kind}";
        return kind == "pdf"
            ? Results.File(PdfReport.Build(data), "application/pdf", name)
            : Results.File(ExcelReport.Build(data), XlsxType, name);
    }
}
