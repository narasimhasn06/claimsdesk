using ClaimsDesk.Claims.Api.Domain;

namespace ClaimsDesk.Claims.Tests;

public class ReconciliationRulesTests
{
    // Default claim: billed 120, allowed 100, insurer paid 80, so the patient owes 20.
    private static InsuranceClaim Claim(ClaimStatus s, decimal billed = 120m, decimal? allowed = 100m,
        decimal? paid = 80m, decimal patientPaid = 0m) =>
        new() { Id = 1, ClaimNumber = "T-1", Status = s, BilledAmount = billed, AllowedAmount = allowed, PaidAmount = paid, PatientPaidAmount = patientPaid };

    [Fact]
    public void A_fully_collected_claim_is_settled()
    {
        var r = ReconciliationRules.Row(Claim(ClaimStatus.Paid, patientPaid: 20m), "Payer");
        Assert.Equal("Settled", r.State);
        Assert.Equal(20m, r.Adjustment);          // 120 billed, 100 allowed
        Assert.Equal(0m, r.OpenBalance);
        Assert.Equal(0m, r.Difference);
    }

    [Fact]
    public void A_claim_where_the_patient_still_owes_says_so()
    {
        var r = ReconciliationRules.Row(Claim(ClaimStatus.PartiallyPaid, patientPaid: 5m), "Payer");
        Assert.Equal("Patient owes", r.State);
        Assert.Equal(15m, r.OpenBalance);
        Assert.Equal(0m, r.Difference);
    }

    [Fact]
    public void Overpaying_is_flagged_for_a_look()
    {
        var r = ReconciliationRules.Row(Claim(ClaimStatus.Paid, patientPaid: 30m), "Payer");
        Assert.Equal("Check", r.State);
        Assert.Equal(-10m, r.Difference);
    }

    [Fact]
    public void A_paid_claim_without_an_allowed_amount_is_flagged() =>
        Assert.Equal("Check", ReconciliationRules.Row(Claim(ClaimStatus.Paid, allowed: null), "Payer").State);

    [Fact]
    public void Denied_and_pending_claims_collect_nothing()
    {
        var denied = ReconciliationRules.Row(Claim(ClaimStatus.Denied, allowed: null, paid: null), "Payer");
        Assert.Equal("Denied", denied.State);
        Assert.Equal(0m, denied.InsurerPaid);
        Assert.Equal("Pending", ReconciliationRules.Row(Claim(ClaimStatus.InReview, allowed: null, paid: null), "Payer").State);
    }

    [Fact]
    public void Totals_add_up()
    {
        var rows = new[]
        {
            ReconciliationRules.Row(Claim(ClaimStatus.Paid, patientPaid: 20m), "A"),            // settled
            ReconciliationRules.Row(Claim(ClaimStatus.PartiallyPaid, patientPaid: 5m), "A"),     // owes 15
            ReconciliationRules.Row(Claim(ClaimStatus.Denied, allowed: null, paid: null), "B"),
        };
        var t = ReconciliationRules.Totals(rows);
        Assert.Equal(3, t.Claims);
        Assert.Equal(360m, t.Billed);
        Assert.Equal(40m, t.Adjustments);
        Assert.Equal(200m, t.Allowed);
        Assert.Equal(160m, t.InsurerPaid);
        Assert.Equal(25m, t.PatientPaid);
        Assert.Equal(185m, t.Collected);
        Assert.Equal(15m, t.OpenBalance);
        Assert.Equal(120m, t.DeniedBilled);
        Assert.Equal(0, t.Checks);
    }
}

public class CollectionsRulesTests
{
    private static readonly DateTime Since = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Money_lands_on_its_day_and_empty_days_are_zero()
    {
        var items = new[]
        {
            new Collected(Since.AddHours(10), 100m, "Aetna", false),
            new Collected(Since.AddHours(12), 20m, "Aetna", true),
            new Collected(Since.AddDays(2).AddHours(23), 5m, "Cigna", true),
        };
        var (perDay, byPayer) = CollectionsRules.Build(items, Since, 3);

        Assert.Equal(3, perDay.Count);
        Assert.Equal(new DateOnly(2026, 12, 1), perDay[0].Day);
        Assert.Equal((100m, 20m), (perDay[0].Insurer, perDay[0].Patient));
        Assert.Equal((0m, 0m), (perDay[1].Insurer, perDay[1].Patient));
        Assert.Equal((0m, 5m), (perDay[2].Insurer, perDay[2].Patient));
        Assert.Equal(new[] { "Aetna", "Cigna" }, byPayer.Select(p => p.Payer).ToArray());
        Assert.Equal(120m, byPayer[0].Insurer + byPayer[0].Patient);
    }

    [Fact]
    public void Money_outside_the_window_is_ignored()
    {
        var items = new[]
        {
            new Collected(Since.AddSeconds(-1), 50m, "Aetna", false),
            new Collected(Since.AddDays(3), 50m, "Aetna", false),     // the first moment after a 3-day window
        };
        var (perDay, byPayer) = CollectionsRules.Build(items, Since, 3);
        Assert.All(perDay, d => Assert.Equal(0m, d.Insurer + d.Patient));
        Assert.Empty(byPayer);
    }
}
