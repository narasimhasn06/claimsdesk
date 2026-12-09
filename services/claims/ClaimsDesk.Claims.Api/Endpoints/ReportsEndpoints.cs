using ClaimsDesk.Claims.Api.Data;
using ClaimsDesk.Claims.Api.Domain;
using ClaimsDesk.Shared.Audit;
using ClaimsDesk.Shared.Auth;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Claims.Api.Endpoints;

public static class ReportsEndpoints
{
    private const int MaxRows = 500;

    public static void MapReportsEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/claims/reports");
        g.MapGet("/reconciliation", ReconciliationReport).RequireAuthorization(Policies.Read);
        g.MapGet("/collections", CollectionsReport).RequireAuthorization(Policies.Read);
        g.MapGet("/denials", DenialsReport).RequireAuthorization(Policies.Read);
    }

    private static async Task<IResult> ReconciliationReport(ClaimsDb db, IAuditLog audit)
    {
        var claims = await db.Claims.AsNoTracking()
            .Select(c => new { Claim = c, Payer = c.Payer!.Name })
            .ToListAsync();
        var all = claims.Select(x => ReconciliationRules.Row(x.Claim, x.Payer)).ToList();

        // Problems first, then who still owes, then the rest, newest claim first.
        var rows = all
            .OrderBy(r => r.State == ReconciliationRules.Check ? 0 : r.State == ReconciliationRules.PatientOwes ? 1 : 2)
            .ThenByDescending(r => r.OpenBalance)
            .ThenByDescending(r => r.ClaimNumber)
            .Take(MaxRows)
            .ToList();

        await audit.WriteAsync("View", "Report", "reconciliation", $"{all.Count} claims");
        return Results.Ok(new { Totals = ReconciliationRules.Totals(all), Rows = rows, Truncated = all.Count > MaxRows });
    }

    private static async Task<IResult> CollectionsReport(ClaimsDb db, int? days)
    {
        var n = Math.Clamp(days ?? 30, 7, 90);
        var since = DateTime.UtcNow.Date.AddDays(-(n - 1));     // n days including today

        // Insurer money: the claim's PaidAmount, dated by its last move into Paid or Partly paid.
        var paid = await db.Claims.AsNoTracking()
            .Where(c => (c.Status == ClaimStatus.Paid || c.Status == ClaimStatus.PartiallyPaid) && c.PaidAmount > 0m)
            .Select(c => new { c.Id, Payer = c.Payer!.Name, Amount = c.PaidAmount ?? 0m, c.UpdatedAt })
            .ToListAsync();
        var ids = paid.Select(c => c.Id).ToList();
        var paidOn = (await db.StatusHistory.AsNoTracking()
                .Where(h => ids.Contains(h.ClaimId) && (h.ToStatus == ClaimStatus.Paid || h.ToStatus == ClaimStatus.PartiallyPaid))
                .GroupBy(h => h.ClaimId)
                .Select(g => new { ClaimId = g.Key, On = g.Max(h => h.ChangedAt) })
                .ToListAsync())
            .ToDictionary(x => x.ClaimId, x => x.On);

        // Patient money: what the Payments service applied to the claim.
        var patient = await db.PatientPayments.AsNoTracking()
            .Where(p => p.PaidAt >= since)
            .Join(db.Claims, p => p.ClaimId, c => c.Id, (p, c) => new { p.PaidAt, p.Amount, Payer = c.Payer!.Name })
            .ToListAsync();

        var items = paid
            .Select(c => new Collected(paidOn.GetValueOrDefault(c.Id, c.UpdatedAt), c.Amount, c.Payer, false))
            .Concat(patient.Select(p => new Collected(p.PaidAt, p.Amount, p.Payer, true)));
        var (perDay, byPayer) = CollectionsRules.Build(items, since, n);

        return Results.Ok(new
        {
            Days = n,
            TotalInsurer = perDay.Sum(d => d.Insurer),
            TotalPatient = perDay.Sum(d => d.Patient),
            PerDay = perDay,
            ByPayer = byPayer
        });
    }

    private static async Task<IResult> DenialsReport(ClaimsDb db, IAuditLog audit, DateOnly? from, DateOnly? to)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var start = from ?? new DateOnly(today.Year, today.Month, 1);     // default: this month so far
        var end = to ?? today;
        if (end < start)
            return Results.Problem("'to' can't be before 'from'.", statusCode: StatusCodes.Status400BadRequest);
        if (end.DayNumber - start.DayNumber > 366)
            return Results.Problem("The date range can't be longer than one year.", statusCode: StatusCodes.Status400BadRequest);

        var denied = await db.Claims.AsNoTracking()
            .Where(c => c.Status == ClaimStatus.Denied && c.DenialReason != null)
            .Select(c => new { c.Id, c.ClaimNumber, Reason = c.DenialReason!, c.UpdatedAt })
            .ToListAsync();
        var ids = denied.Select(c => c.Id).ToList();
        var deniedOn = (await db.StatusHistory.AsNoTracking()
                .Where(h => ids.Contains(h.ClaimId) && h.ToStatus == ClaimStatus.Denied)
                .GroupBy(h => h.ClaimId)
                .Select(g => new { ClaimId = g.Key, On = g.Max(h => h.ChangedAt) })
                .ToListAsync())
            .ToDictionary(x => x.ClaimId, x => x.On);

        var (total, groups) = DenialRules.Build(
            denied.Select(c => new DeniedClaim(c.Id, c.ClaimNumber, c.Reason, deniedOn.GetValueOrDefault(c.Id, c.UpdatedAt))),
            start, end);

        await audit.WriteAsync("View", "Report", "denials", $"{start:yyyy-MM-dd} to {end:yyyy-MM-dd}, {total} claims");
        return Results.Ok(new { From = start, To = end, Total = total, Reasons = groups });
    }
}
