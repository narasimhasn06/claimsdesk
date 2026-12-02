using ClaimsDesk.Claims.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Claims.Api.Endpoints;

public static class ClaimsEndpoints
{
    public static void MapClaimsEndpoints(this WebApplication app)
    {
        app.MapGet("/api/payers", async (ClaimsDb db) =>
            await db.Payers.AsNoTracking().OrderBy(p => p.Name).ToListAsync());

        app.MapGet("/api/claims", async (ClaimsDb db, int page = 1, int pageSize = 20) =>
        {
            page = Math.Max(page, 1);
            pageSize = Math.Clamp(pageSize, 1, 100);
            var query = db.Claims.AsNoTracking().OrderByDescending(c => c.DateOfService).ThenBy(c => c.Id);
            var total = await query.CountAsync();
            var items = await query.Skip((page - 1) * pageSize).Take(pageSize)
                .Select(c => new { c.Id, c.ClaimNumber, c.Status, c.DateOfService, c.BilledAmount, c.PaidAmount, Payer = c.Payer!.Name })
                .ToListAsync();
            return Results.Ok(new { total, page, pageSize, items });
        });
    }
}