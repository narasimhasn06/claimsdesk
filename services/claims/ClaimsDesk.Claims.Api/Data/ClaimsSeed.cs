using Bogus;
using ClaimsDesk.Claims.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Claims.Api.Data;

public static class ClaimsSeed
{
    public static async Task RunAsync(ClaimsDb db, CancellationToken ct)
    {
        if (await db.Payers.AnyAsync(ct)) return;
        Randomizer.Seed = new Random(20261202);

        var payers = new List<Payer>
        {
            new() { Name = "Northwind Health Plan", PayerCode = "NWH01" },
            new() { Name = "Bluepeak Insurance",    PayerCode = "BPK02" },
            new() { Name = "Summit Care Mutual",    PayerCode = "SCM03" }
        };
        db.Payers.AddRange(payers);
        await db.SaveChangesAsync(ct);

        var patients = new Faker<Patient>("en_US")
            .RuleFor(p => p.FirstName, f => f.Name.FirstName())
            .RuleFor(p => p.LastName, f => f.Name.LastName())
            .RuleFor(p => p.DateOfBirth, f => DateOnly.FromDateTime(f.Date.Past(70, new DateTime(2005, 1, 1))))
            .RuleFor(p => p.MemberId, f => "FAKE-" + f.Random.Replace("########"))
            .RuleFor(p => p.PayerId, f => f.PickRandom(payers).Id)
            .Generate(20);
        db.Patients.AddRange(patients);
        await db.SaveChangesAsync(ct);

        string[] denials = ["CO-16 Missing information", "CO-50 Not medically necessary", "CO-97 Bundled service", "PR-1 Deductible"];
        var number = 1000;
        var now = DateTime.UtcNow;
        var claims = new Faker<InsuranceClaim>()
            .RuleFor(c => c.ClaimNumber, _ => $"CLM-2026-{number++:D5}")
            .RuleFor(c => c.Status, f => f.PickRandom<ClaimStatus>())
            .RuleFor(c => c.DateOfService, f => DateOnly.FromDateTime(f.Date.Past(1, new DateTime(2026, 11, 30))))
            .RuleFor(c => c.BilledAmount, f => Math.Round(f.Random.Decimal(80, 2500), 2))
            .FinishWith((f, c) =>
            {
                var patient = f.PickRandom(patients);
                c.PatientId = patient.Id;
                c.PayerId = patient.PayerId;
                c.CreatedAt = c.UpdatedAt = now;
                if (c.Status is ClaimStatus.Paid or ClaimStatus.PartiallyPaid)
                {
                    c.AllowedAmount = Math.Round(c.BilledAmount * f.Random.Decimal(0.6m, 0.9m), 2);
                    c.PaidAmount = c.Status == ClaimStatus.Paid ? c.AllowedAmount : Math.Round(c.AllowedAmount.Value * 0.5m, 2);
                }
                if (c.Status == ClaimStatus.Denied) c.DenialReason = f.PickRandom(denials);
            })
            .Generate(40);
        db.Claims.AddRange(claims);
        await db.SaveChangesAsync(ct);
    }
}