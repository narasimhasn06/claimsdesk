using ClaimsDesk.Claims.Api.Domain;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ClaimsDesk.Claims.Api.Reports;

/// <summary>The report as a landscape A4 PDF: totals, two charts drawn from plain boxes, then the claim table.
/// No images and no fonts to ship: QuestPDF carries its own default font.</summary>
public static class PdfReport
{
    private const int MaxTableRows = 150;
    private const float ChartHeight = 110f;
    private const string Ink = "#1f2937", Muted = "#6b7280", Line = "#d1d5db", Head = "#e7f1fb";
    private const string Insurer = "#1d4ed8", Patient = "#f59e0b", Bad = "#b91c1c";

    static PdfReport() => QuestPDF.Settings.License = LicenseType.Community;

    public static byte[] Build(ReportData d) =>
        Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(28);
            page.DefaultTextStyle(x => x.FontSize(9).FontColor(Ink));

            page.Header().Element(c => Title(c, d));
            page.Content().PaddingVertical(6).Column(col =>
            {
                col.Spacing(14);
                col.Item().Element(c => Tiles(c, d.Reconciliation.Totals));
                col.Item().Row(row =>
                {
                    row.Spacing(18);
                    row.RelativeItem(3).Element(c => CollectionsChart(c, d.Collections));
                    row.RelativeItem(2).Element(c => DenialBars(c, d.Denials));
                });
                col.Item().Element(c => ClaimTable(c, d.Reconciliation));
            });
            page.Footer().AlignCenter().Text(t =>
            {
                t.DefaultTextStyle(x => x.FontSize(8).FontColor(Muted));
                t.Span($"Fake demo data · generated {d.GeneratedAt:yyyy-MM-dd HH:mm} UTC · page ");
                t.CurrentPageNumber();
                t.Span(" of ");
                t.TotalPages();
            });
        })).GeneratePdf();

    private static void Title(IContainer c, ReportData d)
    {
        c.PaddingBottom(8).Row(row =>
        {
            row.RelativeItem().Column(col =>
            {
                col.Item().Text("ClaimsDesk report").FontSize(18).Bold();
                col.Item().Text($"Claims received {ReportText.Range(d.Filter)} · {d.PayerName}").FontSize(10).FontColor(Muted);
            });
            row.ConstantItem(220).Column(col =>
            {
                col.Item().AlignRight().Text("Summit Billing Partners").FontSize(10).Bold();
                col.Item().AlignRight().Text("Billed, collected and denied").FontSize(8).FontColor(Muted);
            });
        });
    }

    private static void Tiles(IContainer c, ReconTotals t)
    {
        var tiles = new (string Label, string Value)[]
        {
            ("Claims", t.Claims.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)),
            ("Billed", ReportText.Money(t.Billed)),
            ("Collected", ReportText.Money(t.Collected)),
            ("Patients still owe", ReportText.Money(t.OpenBalance)),
            ("Denied, not collected", ReportText.Money(t.DeniedBilled)),
            ("Need a look", t.Checks.ToString()),
        };
        c.Row(row =>
        {
            row.Spacing(8);
            foreach (var (label, value) in tiles)
                row.RelativeItem().Border(1).BorderColor(Line).Padding(8).Column(col =>
                {
                    col.Item().Text(label).FontSize(8).FontColor(Muted);
                    col.Item().Text(value).FontSize(14).Bold();
                });
        });
    }

    // ---- charts: bars are boxes whose height or width is the value, so there is nothing to render or install ----

    private static void CollectionsChart(IContainer c, CollectionsData data)
    {
        var peak = data.PerDay.Count == 0 ? 0m : data.PerDay.Max(x => x.Insurer + x.Patient);
        c.Column(col =>
        {
            col.Spacing(4);
            col.Item().Text("Money collected, by payment date").Bold();
            col.Item().Row(row =>
            {
                row.AutoItem().Width(8).Height(8).Background(Insurer);
                row.AutoItem().PaddingLeft(3).PaddingRight(10).Text("Insurers").FontSize(8);
                row.AutoItem().Width(8).Height(8).Background(Patient);
                row.AutoItem().PaddingLeft(3).Text("Patients").FontSize(8);
                row.RelativeItem().AlignRight().Text($"Peak day {ReportText.Money(peak)}").FontSize(8).FontColor(Muted);
            });

            if (peak == 0m)
            {
                col.Item().PaddingVertical(30).AlignCenter().Text("Nothing collected in this range.").FontColor(Muted);
                return;
            }

            var usable = ChartHeight - 1f;                     // 1 pt for the baseline
            var gap = data.PerDay.Count <= 62 ? 0.8f : 0.1f;
            col.Item().Height(ChartHeight).Row(row =>
            {
                foreach (var day in data.PerDay)
                {
                    var patientH = (float)(day.Patient / peak) * usable;
                    var insurerH = (float)(day.Insurer / peak) * usable;
                    row.RelativeItem().PaddingHorizontal(gap).AlignBottom().Column(bar =>
                    {
                        if (patientH > 0.2f) bar.Item().Height(patientH).Background(Patient);
                        if (insurerH > 0.2f) bar.Item().Height(insurerH).Background(Insurer);
                        bar.Item().Height(1f).Background(Line);
                    });
                }
            });
            col.Item().Row(row =>
            {
                var first = data.PerDay[0].Day;
                var last = data.PerDay[^1].Day;
                row.RelativeItem().Text(ReportText.Day(first)).FontSize(8).FontColor(Muted);
                row.RelativeItem().AlignCenter().Text(ReportText.Day(first.AddDays((last.DayNumber - first.DayNumber) / 2))).FontSize(8).FontColor(Muted);
                row.RelativeItem().AlignRight().Text(ReportText.Day(last)).FontSize(8).FontColor(Muted);
            });
        });
    }

    private static void DenialBars(IContainer c, DenialsData data)
    {
        c.Column(col =>
        {
            col.Spacing(4);
            col.Item().Text($"Denials by reason code ({data.Total})").Bold();
            if (data.Reasons.Count == 0)
            {
                col.Item().PaddingVertical(30).AlignCenter().Text("No denials in this range.").FontColor(Muted);
                return;
            }

            var most = data.Reasons.Max(g => g.Count);
            foreach (var g in data.Reasons)
            {
                var label = g.Reason.StartsWith(g.Code, StringComparison.OrdinalIgnoreCase) ? g.Reason : $"{g.Code} {g.Reason}";
                col.Item().Row(row =>
                {
                    row.ConstantItem(140).Text(Cut(label, 30)).FontSize(8);
                    row.RelativeItem().Row(bar =>
                    {
                        bar.RelativeItem(g.Count).Height(9).Background(Bad);
                        if (most > g.Count) bar.RelativeItem(most - g.Count);
                    });
                    row.ConstantItem(26).AlignRight().Text(g.Count.ToString()).FontSize(8).Bold();
                });
            }
        });
    }

    // ---- the claim table ----

    private static void ClaimTable(IContainer c, ReconData recon)
    {
        var rows = recon.Rows.Take(MaxTableRows).ToList();
        c.Column(col =>
        {
            col.Spacing(4);
            col.Item().Text("Claims, problems first").Bold();
            if (rows.Count == 0)
            {
                col.Item().Text("No claims received in this range.").FontColor(Muted);
                return;
            }

            col.Item().Table(table =>
            {
                table.ColumnsDefinition(cols =>
                {
                    cols.ConstantColumn(80);      // claim
                    cols.RelativeColumn();        // payer
                    cols.ConstantColumn(62);      // status
                    for (var i = 0; i < 5; i++) cols.ConstantColumn(66);   // five money columns
                    cols.ConstantColumn(70);      // state
                });

                table.Header(h =>
                {
                    foreach (var (title, right) in new[]
                    {
                        ("Claim", false), ("Payer", false), ("Status", false), ("Billed", true), ("Allowed", true),
                        ("Insurer paid", true), ("Patient paid", true), ("Patient owes", true), ("State", false)
                    })
                    {
                        var cell = h.Cell().Background(Head).Padding(4);
                        if (right) cell.AlignRight().Text(title).Bold().FontSize(8);
                        else cell.Text(title).Bold().FontSize(8);
                    }
                });

                for (var i = 0; i < rows.Count; i++)
                {
                    var r = rows[i];
                    var shade = i % 2 == 0 ? "#ffffff" : "#f8fafc";
                    IContainer Cell() => table.Cell().Background(shade).PaddingVertical(3).PaddingHorizontal(4);

                    Cell().Text(r.ClaimNumber).FontSize(8);
                    Cell().Text(Cut(r.Payer, 40)).FontSize(8);
                    Cell().Text(ReportText.Status(r.Status)).FontSize(8);
                    Cell().AlignRight().Text(ReportText.Money(r.Billed)).FontSize(8);
                    Cell().AlignRight().Text(r.Allowed is null ? "—" : ReportText.Money(r.Allowed.Value)).FontSize(8);
                    Cell().AlignRight().Text(ReportText.Money(r.InsurerPaid)).FontSize(8);
                    Cell().AlignRight().Text(ReportText.Money(r.PatientPaid)).FontSize(8);
                    Cell().AlignRight().Text(ReportText.Money(r.OpenBalance)).FontSize(8);
                    var state = Cell().Text(r.State).FontSize(8);
                    if (r.State == ReconciliationRules.Check) state.FontColor(Bad).Bold();
                }
            });

            if (recon.ClaimCount > rows.Count)
                col.Item().Text($"Showing the first {rows.Count} of {recon.ClaimCount} claims, problems first. The Excel file lists more.")
                    .FontSize(8).FontColor(Muted);
        });
    }

    private static string Cut(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";
}
