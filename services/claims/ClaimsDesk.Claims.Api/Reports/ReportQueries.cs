using ClaimsDesk.Claims.Api.Data;
using ClaimsDesk.Claims.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Claims.Api.Reports;

/// <summary>The database side of the reports. The rules (who owes what, which denial code) stay in Domain/.</summary>
public static class ReportQueries
{
    private static DateTime StartOf(DateOnly d) => d.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    /// <summary>Claims received in [from, to] (either end may be open), one row each, problems first.</summary>
    public static async Task<ReconData> ReconciliationAsync(ClaimsDb db, DateOnly? from, DateOnly? to, int? payerId, int maxRows)
    {
        var q = db.Claims.AsNoTracking();
        if (payerId is not null) q = q.Where(c => c.PayerId == payerId);
        if (from is not null) { var start = StartOf(from.Value); q = q.Where(c => c.CreatedAt >= start); }
        if (to is not null) { var end = StartOf(to.Value.AddDays(1)); q = q.Where(c => c.CreatedAt < end); }

        var claims = await q.Select(c => new { Claim = c, Payer = c.Payer!.Name }).ToListAsync();
        var all = claims.Select(x => ReconciliationRules.Row(x.Claim, x.Payer)).ToList();

        // Problems first, then who still owes, then the rest, newest claim first.
        var rows = all
            .OrderBy(r => r.State == ReconciliationRules.Check ? 0 : r.State == ReconciliationRules.PatientOwes ? 1 : 2)
            .ThenByDescending(r => r.OpenBalance)
            .ThenByDescending(r => r.ClaimNumber)
            .Take(maxRows)
            .ToList();
        return new ReconData(ReconciliationRules.Totals(all), rows, all.Count);
    }

    /// <summary>Money that arrived in the window: insurer payments dated by the claim's last move into Paid or
    /// Partly paid, patient payments by the day they were applied.</summary>
    public static async Task<CollectionsData> CollectionsAsync(ClaimsDb db, DateTime since, int days, int? payerId)
    {
        var paidQuery = db.Claims.AsNoTracking()
            .Where(c => (c.Status == ClaimStatus.Paid || c.Status == ClaimStatus.PartiallyPaid) && c.PaidAmount > 0m);
        if (payerId is not null) paidQuery = paidQuery.Where(c => c.PayerId == payerId);
        var paid = await paidQuery
            .Select(c => new { c.Id, Payer = c.Payer!.Name, Amount = c.PaidAmount ?? 0m, c.UpdatedAt })
            .ToListAsync();

        var ids = paid.Select(c => c.Id).ToList();
        var paidOn = (await db.StatusHistory.AsNoTracking()
                .Where(h => ids.Contains(h.ClaimId) && (h.ToStatus == ClaimStatus.Paid || h.ToStatus == ClaimStatus.PartiallyPaid))
                .GroupBy(h => h.ClaimId)
                .Select(g => new { ClaimId = g.Key, On = g.Max(h => h.ChangedAt) })
                .ToListAsync())
            .ToDictionary(x => x.ClaimId, x => x.On);

        var patientQuery = db.PatientPayments.AsNoTracking()
            .Where(p => p.PaidAt >= since)
            .Join(db.Claims, p => p.ClaimId, c => c.Id, (p, c) => new { p.PaidAt, p.Amount, c.PayerId, Payer = c.Payer!.Name });
        if (payerId is not null) patientQuery = patientQuery.Where(x => x.PayerId == payerId);
        var patient = await patientQuery.ToListAsync();

        var items = paid
            .Select(c => new Collected(paidOn.GetValueOrDefault(c.Id, c.UpdatedAt), c.Amount, c.Payer, false))
            .Concat(patient.Select(p => new Collected(p.PaidAt, p.Amount, p.Payer, true)));
        var (perDay, byPayer) = CollectionsRules.Build(items, since, days);

        return new CollectionsData(days, perDay.Sum(d => d.Insurer), perDay.Sum(d => d.Patient), perDay, byPayer);
    }

    /// <summary>Denials whose denied-on date falls in [from, to], grouped by denial code.</summary>
    public static async Task<DenialsData> DenialsAsync(ClaimsDb db, DateOnly from, DateOnly to, int? payerId)
    {
        var deniedQuery = db.Claims.AsNoTracking().Where(c => c.Status == ClaimStatus.Denied && c.DenialReason != null);
        if (payerId is not null) deniedQuery = deniedQuery.Where(c => c.PayerId == payerId);
        var denied = await deniedQuery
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
            from, to);
        return new DenialsData(from, to, total, groups);
    }

    /// <summary>All three, for one filter. They share one DbContext, so they run one after the other.</summary>
    public static async Task<ReportData> LoadAsync(ClaimsDb db, ReportFilter f, int maxRows, DateTime now)
    {
        var payerName = "All payers";
        if (f.PayerId is not null)
            payerName = await db.Payers.AsNoTracking().Where(p => p.Id == f.PayerId).Select(p => p.Name).FirstOrDefaultAsync()
                        ?? $"Payer {f.PayerId}";

        var recon = await ReconciliationAsync(db, f.From, f.To, f.PayerId, maxRows);
        var collections = await CollectionsAsync(db, f.FromUtc, f.Days, f.PayerId);
        var denials = await DenialsAsync(db, f.From, f.To, f.PayerId);
        return new ReportData(f, payerName, recon, collections, denials, now);
    }
}
