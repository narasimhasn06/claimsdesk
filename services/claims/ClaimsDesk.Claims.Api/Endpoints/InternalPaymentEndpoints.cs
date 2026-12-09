using System.Security.Cryptography;
using System.Text;
using ClaimsDesk.Claims.Api.Data;
using ClaimsDesk.Claims.Api.Domain;
using ClaimsDesk.Shared.Audit;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Claims.Api.Endpoints;

public sealed record ApplyPaymentRequest(string PaymentId, int ClaimId, decimal Amount, string Currency);

public static class InternalPaymentEndpoints
{
    public static void MapInternalPaymentEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/internal").AllowAnonymous();      // no route in the gateway; the secret is the guard
        g.MapGet("/claims/{id:int}/balance", Balance);
        g.MapPost("/patient-payments", Apply);
        g.MapGet("/patient-payments", ListPayments);              // for the Payments service's ledger check
    }

    private static bool Allowed(HttpRequest req, IConfiguration cfg)
    {
        var secret = cfg["Internal:Secret"] ?? "";
        var given = req.Headers["X-Internal-Secret"].ToString();
        return secret.Length > 0 &&
               CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(given));
    }

    private static async Task<IResult> Balance(int id, HttpRequest req, IConfiguration cfg, ClaimsDb db)
    {
        if (!Allowed(req, cfg)) return Results.Unauthorized();
        var c = await db.Claims.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (c is null) return Results.NotFound();
        return Results.Ok(new
        {
            claimId = c.Id, claimNumber = c.ClaimNumber, patientId = c.PatientId,
            balanceDue = ClaimRules.PatientBalance(c)
        });
    }

    // Every patient payment applied on a claim, so the Payments service can compare its own ledger with ours.
    private static async Task<IResult> ListPayments(HttpRequest req, IConfiguration cfg, ClaimsDb db)
    {
        if (!Allowed(req, cfg)) return Results.Unauthorized();
        var rows = await db.PatientPayments.AsNoTracking()
            .OrderByDescending(p => p.PaidAt).Take(5000)
            .Select(p => new { p.PaymentId, p.ClaimId, p.Amount, p.Currency })
            .ToListAsync();
        return Results.Ok(rows);
    }

    private static async Task<IResult> Apply(ApplyPaymentRequest r, HttpRequest req, IConfiguration cfg,
        ClaimsDb db, IAuditLog audit)
    {
        if (!Allowed(req, cfg)) return Results.Unauthorized();
        if (string.IsNullOrWhiteSpace(r.PaymentId) || r.PaymentId.Length > 64 || r.Amount <= 0m)
            return Results.Problem("A payment id and a positive amount are required.", statusCode: StatusCodes.Status400BadRequest);

        if (await db.PatientPayments.AnyAsync(p => p.PaymentId == r.PaymentId))
            return Results.Ok(new { applied = false });                   // seen before: nothing changes

        var claim = await db.Claims.FirstOrDefaultAsync(c => c.Id == r.ClaimId);
        if (claim is null) return Results.NotFound();

        claim.PatientPaidAmount += r.Amount;       // UpdatedAt stays as it is: this is not a status change
        db.PatientPayments.Add(new PatientPayment
        {
            ClaimId = claim.Id, PaymentId = r.PaymentId, Amount = r.Amount,
            Currency = r.Currency, PaidAt = DateTime.UtcNow
        });
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Problem("The claim changed while saving. Try again.", statusCode: StatusCodes.Status409Conflict);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            if (await db.PatientPayments.AnyAsync(p => p.PaymentId == r.PaymentId))
                return Results.Ok(new { applied = false });               // a parallel delivery won the race
            throw;
        }

        await audit.WriteAsync("PatientPayment", "Claim", claim.Id.ToString(), $"{r.Amount:0.00} {r.Currency}");
        return Results.Ok(new { applied = true, balanceDue = ClaimRules.PatientBalance(claim) });
    }
}