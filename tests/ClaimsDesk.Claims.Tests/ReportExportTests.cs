using System.Text;
using ClaimsDesk.Claims.Api.Domain;
using ClaimsDesk.Claims.Api.Reports;
using ClosedXML.Excel;

namespace ClaimsDesk.Claims.Tests;

public class ReportFilterTests
{
    private static DateOnly D(int month, int day) => new(2026, month, day);

    [Fact]
    public void A_range_that_ends_before_it_starts_is_refused() =>
        Assert.NotNull(ReportFilter.Check(D(12, 5), D(12, 4)));

    [Fact]
    public void One_day_and_one_year_are_fine_but_more_is_refused()
    {
        Assert.Null(ReportFilter.Check(D(12, 5), D(12, 5)));
        Assert.Null(ReportFilter.Check(D(1, 1), D(1, 1).AddDays(366)));
        Assert.NotNull(ReportFilter.Check(D(1, 1), D(1, 1).AddDays(367)));
    }

    [Fact]
    public void Days_counts_both_ends() =>
        Assert.Equal(7, new ReportFilter(D(12, 1), D(12, 7), null).Days);
}

public class ReportFileTests
{
    private static InsuranceClaim Claim(int id, ClaimStatus s, decimal billed, decimal? allowed, decimal? paid, decimal patientPaid = 0m) =>
        new() { Id = id, ClaimNumber = $"CLM-T-{id:D3}", Status = s, BilledAmount = billed, AllowedAmount = allowed, PaidAmount = paid, PatientPaidAmount = patientPaid };

    private static readonly DateTime Since = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly ReportFilter Filter = new(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 3), null);

    // Settled (paid 80, patient 20), Patient owes (15 left), Denied.
    private static ReportData Sample()
    {
        var rows = new List<ReconRow>
        {
            ReconciliationRules.Row(Claim(1, ClaimStatus.Paid, 120m, 100m, 80m, 20m), "Aetna"),
            ReconciliationRules.Row(Claim(2, ClaimStatus.PartiallyPaid, 120m, 100m, 80m, 5m), "Cigna"),
            ReconciliationRules.Row(Claim(3, ClaimStatus.Denied, 120m, null, null), "Aetna"),
        };
        // The same order the report uses: problems first, then who owes, then the rest, newest first.
        rows = rows.OrderBy(r => r.State == ReconciliationRules.Check ? 0 : r.State == ReconciliationRules.PatientOwes ? 1 : 2)
            .ThenByDescending(r => r.OpenBalance).ThenByDescending(r => r.ClaimNumber).ToList();

        var (perDay, byPayer) = CollectionsRules.Build(
            [new Collected(Since.AddHours(9), 80m, "Aetna", false), new Collected(Since.AddDays(1).AddHours(9), 5m, "Cigna", true)],
            Since, 3);
        var (denied, groups) = DenialRules.Build(
            [new DeniedClaim(3, "CLM-T-003", "CO-16 Missing information", Since.AddDays(1))], Filter.From, Filter.To);

        return new ReportData(Filter, "All payers",
            new ReconData(ReconciliationRules.Totals(rows), rows, rows.Count),
            new CollectionsData(3, perDay.Sum(d => d.Insurer), perDay.Sum(d => d.Patient), perDay, byPayer),
            new DenialsData(Filter.From, Filter.To, denied, groups),
            new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc));
    }

    private static ReportData Empty()
    {
        var (perDay, byPayer) = CollectionsRules.Build([], Since, 3);
        var rows = new List<ReconRow>();
        return new ReportData(Filter, "All payers",
            new ReconData(ReconciliationRules.Totals(rows), rows, 0),
            new CollectionsData(3, 0m, 0m, perDay, byPayer),
            new DenialsData(Filter.From, Filter.To, 0, []),
            new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc));
    }

    private static string Header(byte[] pdf) => Encoding.ASCII.GetString(pdf, 0, 4);

    [Fact]
    public void The_workbook_has_four_sheets_and_one_row_per_claim()
    {
        using var wb = new XLWorkbook(new MemoryStream(ExcelReport.Build(Sample())));
        Assert.Equal(new[] { "Summary", "Claims", "Collections", "Denials" }, wb.Worksheets.Select(w => w.Name).ToArray());

        var claims = wb.Worksheet("Claims");
        Assert.Equal("Claim", claims.Cell(1, 1).GetString());
        Assert.Equal("CLM-T-002", claims.Cell(2, 1).GetString());      // the patient who still owes comes first
        Assert.Equal(15d, claims.Cell(2, 8).GetDouble());               // patient owes
        Assert.Equal("CLM-T-003", claims.Cell(3, 1).GetString());
        Assert.Equal("CLM-T-001", claims.Cell(4, 1).GetString());
        Assert.True(claims.Cell(5, 1).IsEmpty());
    }

    [Fact]
    public void The_summary_sheet_carries_the_totals()
    {
        using var wb = new XLWorkbook(new MemoryStream(ExcelReport.Build(Sample())));
        var s = wb.Worksheet("Summary");
        Assert.Equal("Claims", s.Cell(5, 1).GetString());
        Assert.Equal(3d, s.Cell(5, 2).GetDouble());
        Assert.Equal("Billed", s.Cell(6, 1).GetString());
        Assert.Equal(360d, s.Cell(6, 2).GetDouble());
    }

    [Fact]
    public void An_empty_range_still_makes_a_workbook()
    {
        using var wb = new XLWorkbook(new MemoryStream(ExcelReport.Build(Empty())));
        Assert.Equal(4, wb.Worksheets.Count);
        Assert.Equal("No denials in this range.", wb.Worksheet("Denials").Cell(2, 1).GetString());
    }

    [Fact]
    public void The_pdf_is_a_pdf()
    {
        var pdf = PdfReport.Build(Sample());
        Assert.Equal("%PDF", Header(pdf));
        Assert.True(pdf.Length > 2000);
    }

    [Fact]
    public void An_empty_range_still_makes_a_pdf() =>
        Assert.Equal("%PDF", Header(PdfReport.Build(Empty())));

    [Fact]
    public void A_year_of_days_and_a_long_table_still_make_a_pdf()
    {
        var since = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var items = Enumerable.Range(0, 367).Select(i => new Collected(since.AddDays(i).AddHours(9), 10m + i, "Aetna", i % 3 == 0)).ToList();
        var (perDay, byPayer) = CollectionsRules.Build(items, since, 367);
        var rows = Enumerable.Range(1, 400)
            .Select(i => ReconciliationRules.Row(Claim(i, ClaimStatus.Paid, 120m, 100m, 80m, 20m), "Aetna")).ToList();
        var data = Sample() with
        {
            Reconciliation = new ReconData(ReconciliationRules.Totals(rows), rows, rows.Count),
            Collections = new CollectionsData(367, perDay.Sum(d => d.Insurer), perDay.Sum(d => d.Patient), perDay, byPayer),
        };
        Assert.Equal("%PDF", Header(PdfReport.Build(data)));
    }
}
