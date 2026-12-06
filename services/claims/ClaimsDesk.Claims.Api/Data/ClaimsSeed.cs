using Bogus;
using ClaimsDesk.Claims.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Claims.Api.Data;

public static class ClaimsSeed
{
    private static readonly string[] Cpt = ["99213", "99214", "99203", "93000", "36415", "80053", "85025", "71046"];
    private static readonly string[] Icd = ["E11.9", "I10", "J06.9", "M54.50", "Z00.00", "R51.9", "E78.5", "K21.9"];
    private static readonly string[] Denials =
        ["CO-16 Missing information", "CO-50 Not medically necessary", "CO-97 Bundled service", "PR-1 Deductible"];
    private static readonly (string First, string Last, DateOnly Dob, string MemberId, string PayerCode)[] EvalPatients =
    [
        ("Maria",  "Lopez",  new DateOnly(1984, 3, 12),  "FAKE-EV000001", "NWH01"),
        ("James",  "Carter", new DateOnly(1971, 11, 2),  "FAKE-EV000002", "BPK02"),
        ("Aisha",  "Khan",   new DateOnly(1992, 6, 25),  "FAKE-EV000003", "SCM03"),
        ("Robert", "Nguyen", new DateOnly(1958, 1, 30),  "FAKE-EV000004", "NWH01"),
        ("Emily",  "Brooks", new DateOnly(2001, 9, 14),  "FAKE-EV000005", "BPK02")
    ];

    public static async Task RunAsync(ClaimsDb db, CancellationToken ct)
    {
        if (await db.Payers.AnyAsync(ct)) { await EnsureEvalPatientsAsync(db, ct); return; }
        Randomizer.Seed = new Random(20261202);   // the same fake data every time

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
            .FinishWith((_, p) => p.MemberIdHash = db.Cipher.Hash(p.MemberId))
            .Generate(20);
        db.Patients.AddRange(patients);
        await db.SaveChangesAsync(ct);

        var number = 1000;
        var index = 0;
        var now = DateTime.UtcNow;
        var claims = new Faker<InsuranceClaim>()
            .RuleFor(c => c.ClaimNumber, _ => $"CLM-2026-{number++:D5}")
            .RuleFor(c => c.Status, f => f.PickRandom<ClaimStatus>())
            .RuleFor(c => c.DateOfService, f => DateOnly.FromDateTime(f.Date.Past(1, new DateTime(2026, 11, 30))))
            .FinishWith((f, c) =>
            {
                var patient = f.PickRandom(patients);
                c.PatientId = patient.Id;
                c.PayerId = patient.PayerId;
                // spread the 40 claims over the last 30 days (same pattern every run)
                var created = now.AddDays(-(index % 30)).AddHours(-(index * 5 % 20));
                index++;
                c.CreatedAt = created;
                c.UpdatedAt = created.AddHours(2);

                var lineCount = f.Random.Int(1, 4);
                for (var i = 1; i <= lineCount; i++)
                    c.Lines.Add(new ClaimLine
                    {
                        LineNumber = i,
                        CptCode = f.PickRandom(Cpt),
                        IcdCodes = string.Join(',', f.PickRandom(Icd, f.Random.Int(1, 2))),
                        Units = f.Random.Int(1, 3),
                        ChargeAmount = Math.Round(f.Random.Decimal(40, 600), 2)
                    });
                c.BilledAmount = c.Lines.Sum(l => l.ChargeAmount * l.Units);

                if (c.Status is ClaimStatus.Paid or ClaimStatus.PartiallyPaid)
                {
                    c.AllowedAmount = Math.Round(c.BilledAmount * f.Random.Decimal(0.6m, 0.9m), 2);
                    c.PaidAmount = c.Status == ClaimStatus.Paid ? c.AllowedAmount : Math.Round(c.AllowedAmount.Value * 0.5m, 2);
                }
                if (c.Status == ClaimStatus.Denied) c.DenialReason = f.PickRandom(Denials);

                c.History.Add(new ClaimStatusChange { ToStatus = ClaimStatus.Submitted, ChangedBy = "seed", ChangedAt = created });
                if (c.Status != ClaimStatus.Submitted)
                    c.History.Add(new ClaimStatusChange { FromStatus = ClaimStatus.Submitted, ToStatus = ClaimStatus.InReview, ChangedBy = "seed", ChangedAt = created.AddHours(1) });
                if (c.Status is not (ClaimStatus.Submitted or ClaimStatus.InReview))
                    c.History.Add(new ClaimStatusChange { FromStatus = ClaimStatus.InReview, ToStatus = c.Status, ChangedBy = "seed", ChangedAt = created.AddHours(2) });
            })
            .Generate(40);
        db.Claims.AddRange(claims);
        await db.SaveChangesAsync(ct);
        await EnsureEvalPatientsAsync(db, ct);
    }

    private static async Task EnsureEvalPatientsAsync(ClaimsDb db, CancellationToken ct)
    {
        var payers = await db.Payers.ToDictionaryAsync(p => p.PayerCode, p => p.Id, ct);
        foreach (var (first, last, dob, memberId, payerCode) in EvalPatients)
        {
            var hash = db.Cipher.Hash(memberId);
            if (await db.Patients.AnyAsync(p => p.MemberIdHash == hash, ct)) continue;
            db.Patients.Add(new Patient
            {
                FirstName = first, LastName = last, DateOfBirth = dob,
                MemberId = memberId, MemberIdHash = hash, PayerId = payers[payerCode]
            });
        }
        await db.SaveChangesAsync(ct);
    }
}