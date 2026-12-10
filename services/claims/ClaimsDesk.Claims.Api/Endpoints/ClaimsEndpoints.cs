using System.Security.Claims;
using ClaimsDesk.Claims.Api.Contracts;
using ClaimsDesk.Claims.Api.Data;
using ClaimsDesk.Claims.Api.Domain;
using ClaimsDesk.Claims.Api.Notifications;
using ClaimsDesk.Shared.Audit;
using ClaimsDesk.Shared.Auth;
using ClaimsDesk.Shared.Text;
using ClaimsDesk.Shared.Validation;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Claims.Api.Endpoints;

public static class ClaimsEndpoints
{
    public static void MapClaimsEndpoints(this WebApplication app)
    {
        app.MapGet("/api/payers", async (ClaimsDb db) =>
            await db.Payers.AsNoTracking().OrderBy(p => p.Name).ToListAsync())
            .RequireAuthorization(Policies.Read);

        var claims = app.MapGroup("/api/claims");
        claims.MapGet("", ListClaims).RequireAuthorization(Policies.Read);
        claims.MapGet("/{id:int}", GetClaim).RequireAuthorization(Policies.Read);
        claims.MapPost("", CreateClaim).RequireAuthorization(Policies.Edit)
            .AddEndpointFilter<ValidationFilter<CreateClaimRequest>>();
        claims.MapPost("/{id:int}/status", ChangeStatus).RequireAuthorization(Policies.Edit)
            .AddEndpointFilter<ValidationFilter<ChangeStatusRequest>>();
        claims.MapPost("/import", ImportClaim).RequireAuthorization(Policies.Edit)
            .AddEndpointFilter<ValidationFilter<ImportClaimRequest>>();
        claims.MapGet("/test-error", () => { throw new InvalidOperationException("Test error from the Claims service."); })
            .RequireAuthorization(Policies.Admin);
        claims.MapGet("/summary", Summary).RequireAuthorization(Policies.Read);

        app.MapGet("/api/patients/{id:int}", GetPatient).RequireAuthorization(Policies.Edit);
        app.MapGet("/api/audit/verify", async (ClaimsDb db) =>
        {
            var (ok, checkedRows, brokenAtId) = await AuditChain.VerifyAsync(db);
            return Results.Ok(new { ok, checkedRows, brokenAtId });
        }).RequireAuthorization(Policies.Admin);
    }

    private static async Task<IResult> ListClaims(ClaimsDb db, ClaimStatus? status, int? payerId,
        DateOnly? from, DateOnly? to, string? search, int page = 1, int pageSize = 20)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var q = db.Claims.AsNoTracking();
        if (status is not null) q = q.Where(c => c.Status == status);
        if (payerId is not null) q = q.Where(c => c.PayerId == payerId);
        if (from is not null) q = q.Where(c => c.DateOfService >= from);
        if (to is not null) q = q.Where(c => c.DateOfService <= to);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            q = q.Where(c => c.ClaimNumber.Contains(term));
        }

        var total = await q.CountAsync();
        var items = await q.OrderByDescending(c => c.DateOfService).ThenBy(c => c.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(c => new { c.Id, c.ClaimNumber, c.Status, c.DateOfService, c.BilledAmount, c.PaidAmount, Payer = c.Payer!.Name })
            .ToListAsync();
        return Results.Ok(new { total, page, pageSize, items });
    }

    private static async Task<IResult> GetClaim(int id, ClaimsDb db, ClaimsPrincipal user, IAuditLog audit)
    {
        var c = await db.Claims.AsNoTracking()
            .Include(c => c.Payer)
            .Include(c => c.Patient)
            .Include(c => c.Lines.OrderBy(l => l.LineNumber))
            .Include(c => c.History.OrderBy(h => h.Id))
            .AsSplitQuery()
            .FirstOrDefaultAsync(c => c.Id == id);
        if (c is null) return Results.NotFound();

        var showPatient = user.IsInRole(Roles.Admin) || user.IsInRole(Roles.Biller);   // minimum necessary
        await audit.WriteAsync("View", "Claim", id.ToString(), showPatient ? "with patient" : "without patient");

        return Results.Ok(new
        {
            c.Id, c.ClaimNumber, c.Status, c.DateOfService, c.BilledAmount, c.AllowedAmount, c.PaidAmount, c.DenialReason, c.PatientPaidAmount, 
            PatientBalance = ClaimRules.PatientBalance(c),
            Payer = c.Payer!.Name,
            Patient = showPatient
                ? new { c.Patient!.Id, c.Patient.FirstName, c.Patient.LastName, c.Patient.DateOfBirth, c.Patient.MemberId }
                : null,
            Lines = c.Lines.Select(l => new { l.LineNumber, l.CptCode, IcdCodes = l.IcdCodes.Split(','), l.Units, l.ChargeAmount }),
            History = c.History.Select(h => new { h.FromStatus, h.ToStatus, h.ChangedBy, h.ChangedAt, h.Note })
        });
    }

    private static async Task<IResult> CreateClaim(CreateClaimRequest req, ClaimsDb db, ClaimsPrincipal user,
        IAuditLog audit, TimeProvider clock)
    {
        var patient = await db.Patients.Where(p => p.Id == req.PatientId)
            .Select(p => new { p.Id, p.PayerId }).FirstOrDefaultAsync();   // no need to decrypt anything
        if (patient is null) return Results.Problem("Patient not found.", statusCode: StatusCodes.Status400BadRequest);

        var now = clock.GetUtcNow().UtcDateTime;
        var claim = new InsuranceClaim
        {
            ClaimNumber = await NextClaimNumberAsync(db, now.Year),
            PatientId = patient.Id,
            PayerId = patient.PayerId,
            DateOfService = req.DateOfService,
            Status = ClaimStatus.Submitted,
            CreatedAt = now,
            UpdatedAt = now,
            Lines = req.Lines.Select((l, i) => new ClaimLine
            {
                LineNumber = i + 1,
                CptCode = l.CptCode.ToUpperInvariant(),
                IcdCodes = string.Join(',', l.IcdCodes.Select(code => code.ToUpperInvariant())),
                Units = l.Units,
                ChargeAmount = l.ChargeAmount
            }).ToList()
        };
        claim.BilledAmount = claim.Lines.Sum(l => l.ChargeAmount * l.Units);
        claim.History.Add(new ClaimStatusChange { ToStatus = ClaimStatus.Submitted, ChangedBy = Who(user), ChangedAt = now });

        db.Claims.Add(claim);
        await db.SaveChangesAsync();
        await audit.WriteAsync("Create", "Claim", claim.Id.ToString(), claim.ClaimNumber);
        return Results.Created($"/api/claims/{claim.Id}", new { claim.Id, claim.ClaimNumber, claim.BilledAmount });
    }

        private static async Task<IResult> ChangeStatus(int id, ChangeStatusRequest req, ClaimsDb db, ClaimsPrincipal user,
        IAuditLog audit, TimeProvider clock, DenialNotifier notifier, ClaimEventNotifier events, CancellationToken ct)
    {
        var claim = await db.Claims.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (claim is null) return Results.NotFound();
        if (!ClaimRules.CanMove(claim.Status, req.Status))
            return Results.Problem($"A claim can't move from {StatusText.Label(claim.Status)} to {StatusText.Label(req.Status)}.", statusCode: StatusCodes.Status409Conflict);
        if (req.AllowedAmount > claim.BilledAmount)
            return Results.Problem("Allowed can't be more than billed.", statusCode: StatusCodes.Status400BadRequest);

        var from = claim.Status;
        var now = clock.GetUtcNow().UtcDateTime;
        db.StatusHistory.Add(new ClaimStatusChange
        {
            ClaimId = claim.Id, FromStatus = from, ToStatus = req.Status, ChangedBy = Who(user), ChangedAt = now, Note = req.Note
        });
        claim.Status = req.Status;
        claim.UpdatedAt = now;
        if (req.Status is ClaimStatus.Paid or ClaimStatus.PartiallyPaid)
        {
            claim.AllowedAmount = req.AllowedAmount;
            claim.PaidAmount = req.PaidAmount;
        }
        claim.DenialReason = req.Status == ClaimStatus.Denied ? req.DenialReason : null;

        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Problem("Someone else changed this claim. Reload it and try again.", statusCode: StatusCodes.Status409Conflict);
        }
        await audit.WriteAsync("StatusChange", "Claim", id.ToString(), $"{from} -> {req.Status}");

        if (req.Status == ClaimStatus.Denied && from != ClaimStatus.Denied)     // only a real change to Denied alerts
        {
            var payerName = await db.Payers.Where(p => p.Id == claim.PayerId).Select(p => p.Name).FirstAsync(ct);
            await notifier.SendAsync(claim.Id, claim.ClaimNumber, payerName, claim.DenialReason, ct);
        }

        if (req.Status is ClaimStatus.Paid or ClaimStatus.PartiallyPaid or ClaimStatus.Denied && from != req.Status)
        {
            await events.SendAsync(claim, ct);
        }

        return Results.NoContent();
    }

    private static async Task<IResult> GetPatient(int id, ClaimsDb db, IAuditLog audit)
    {
        var p = await db.Patients.AsNoTracking().Include(p => p.Payer).FirstOrDefaultAsync(p => p.Id == id);
        if (p is null) return Results.NotFound();
        await audit.WriteAsync("View", "Patient", id.ToString());
        return Results.Ok(new { p.Id, p.FirstName, p.LastName, p.DateOfBirth, p.MemberId, Payer = p.Payer!.Name });
    }

    private static async Task<string> NextClaimNumberAsync(ClaimsDb db, int year)
    {
        var prefix = $"CLM-{year}-";
        var last = await db.Claims.Where(c => c.ClaimNumber.StartsWith(prefix))
            .OrderByDescending(c => c.ClaimNumber).Select(c => c.ClaimNumber).FirstOrDefaultAsync();
        var next = last is null ? 1 : int.Parse(last[prefix.Length..]) + 1;
        return $"{prefix}{next:D5}";
    }

    private static async Task<IResult> ImportClaim(ImportClaimRequest req, ClaimsDb db, ClaimsPrincipal user,
        IAuditLog audit, TimeProvider clock, DenialNotifier notifier, ClaimEventNotifier events, CancellationToken ct)
    {
        var existing = await db.Claims.Where(c => c.SourceDocumentId == req.SourceDocumentId)
            .Select(c => new { c.Id, c.ClaimNumber }).FirstOrDefaultAsync();
        if (existing is not null) return Results.Ok(new { existing.Id, existing.ClaimNumber });

        var hash = db.Cipher.Hash(req.MemberId);
        var patient = await db.Patients.Where(p => p.MemberIdHash == hash)
            .Select(p => new { p.Id, p.PayerId, PayerName = p.Payer!.Name }).FirstOrDefaultAsync();
        if (patient is null)
            return Results.Problem("No patient on file with this member id.", statusCode: StatusCodes.Status404NotFound);
        if (!string.IsNullOrWhiteSpace(req.PayerName) &&
            !string.Equals(req.PayerName.Trim(), patient.PayerName, StringComparison.OrdinalIgnoreCase))
            return Results.Problem("The payer on the document doesn't match the patient's plan.", statusCode: StatusCodes.Status409Conflict);

        var now = clock.GetUtcNow().UtcDateTime;
        var who = $"{Who(user)} (from document)";
        var claim = new InsuranceClaim
        {
            ClaimNumber = await NextClaimNumberAsync(db, now.Year),
            PatientId = patient.Id,
            PayerId = patient.PayerId,
            DateOfService = req.DateOfService,
            Status = req.Status,
            AllowedAmount = req.AllowedAmount,
            PaidAmount = req.PaidAmount,
            DenialReason = req.Status == ClaimStatus.Denied ? req.DenialReason : null,
            SourceDocumentId = req.SourceDocumentId,
            CreatedAt = now,
            UpdatedAt = now,
            Lines = req.Lines.Select((l, i) => new ClaimLine
            {
                LineNumber = i + 1,
                CptCode = l.CptCode.ToUpperInvariant(),
                IcdCodes = string.Join(',', l.IcdCodes.Select(code => code.ToUpperInvariant())),
                Units = l.Units,
                ChargeAmount = l.ChargeAmount
            }).ToList()
        };
        claim.BilledAmount = claim.Lines.Sum(l => l.ChargeAmount * l.Units);
        claim.History.Add(new ClaimStatusChange { ToStatus = ClaimStatus.Submitted, ChangedBy = who, ChangedAt = now });
        claim.History.Add(new ClaimStatusChange { FromStatus = ClaimStatus.Submitted, ToStatus = ClaimStatus.InReview, ChangedBy = who, ChangedAt = now });
        claim.History.Add(new ClaimStatusChange { FromStatus = ClaimStatus.InReview, ToStatus = req.Status, ChangedBy = who, ChangedAt = now });

        db.Claims.Add(claim);
        await db.SaveChangesAsync();
        if (claim.Status == ClaimStatus.Denied)
        {
            var payerName = await db.Payers.Where(p => p.Id == claim.PayerId).Select(p => p.Name).FirstAsync(ct);
            await notifier.SendAsync(claim.Id, claim.ClaimNumber, payerName, claim.DenialReason, ct);
        }
        
        if (claim.Status is ClaimStatus.Paid or ClaimStatus.PartiallyPaid or ClaimStatus.Denied)
            await events.SendAsync(claim, ct);
        
        await audit.WriteAsync("Import", "Claim", claim.Id.ToString(), $"{claim.ClaimNumber} from document {req.SourceDocumentId}");
        return Results.Created($"/api/claims/{claim.Id}", new { claim.Id, claim.ClaimNumber });
    }

    private static async Task<IResult> Summary(ClaimsDb db, TimeProvider clock)
    {
        var q = db.Claims.AsNoTracking();

        var byStatus = await q.GroupBy(c => c.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync();

        // Group by the denial code, so "CO-16" and "CO-16 Missing information" are one bar.
        var deniedReasons = await q.Where(c => c.Status == ClaimStatus.Denied && c.DenialReason != null)
            .Select(c => c.DenialReason!)
            .ToListAsync();
        var denialReasons = deniedReasons
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .GroupBy(ClaimRules.DenialCode)
            .Select(g => new
            {
                // show the most common full wording for this code
                Reason = g.GroupBy(r => r.Trim()).OrderByDescending(x => x.Count()).ThenBy(x => x.Key).First().Key,
                Count = g.Count()
            })
            .OrderByDescending(x => x.Count).ThenBy(x => x.Reason)
            .Take(6)
            .ToList();

        var byPayer = await q.GroupBy(c => c.Payer!.Name)
            .Select(g => new { Payer = g.Key, Billed = g.Sum(c => c.BilledAmount), Paid = g.Sum(c => c.PaidAmount ?? 0m) })
            .OrderBy(x => x.Payer)
            .ToListAsync();

        var since = clock.GetUtcNow().UtcDateTime.Date.AddDays(-13);     // 14 days including today
        var received = (await q.Where(c => c.CreatedAt >= since)
                .GroupBy(c => c.CreatedAt.Date)
                .Select(g => new { Day = g.Key, Count = g.Count() })
                .ToListAsync())
            .ToDictionary(x => DateOnly.FromDateTime(x.Day), x => x.Count);
        var perDay = Enumerable.Range(0, 14)
            .Select(i => DateOnly.FromDateTime(since.AddDays(i)))
            .Select(d => new { Day = d, Count = received.GetValueOrDefault(d) })
            .ToList();

        return Results.Ok(new
        {
            Total = byStatus.Sum(x => x.Count),
            Billed = byPayer.Sum(x => x.Billed),
            Paid = byPayer.Sum(x => x.Paid),
            ByStatus = byStatus,
            DenialReasons = denialReasons,
            ByPayer = byPayer,
            PerDay = perDay
        });
    }

    private static string Who(ClaimsPrincipal user) => user.FindFirstValue("email") ?? "unknown";
}