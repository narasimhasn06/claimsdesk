using ClaimsDesk.Claims.Api.Domain;
using ClosedXML.Excel;

namespace ClaimsDesk.Claims.Api.Reports;

/// <summary>The report as an Excel workbook: a summary sheet, then one sheet per report.</summary>
public static class ExcelReport
{
    private const string MoneyFormat = "$#,##0.00";
    private const string DateFormat = "yyyy-mm-dd";
    private static readonly XLColor HeaderFill = XLColor.FromHtml("#E7F1FB");

    public static byte[] Build(ReportData d)
    {
        using var wb = new XLWorkbook();
        SummarySheet(wb.Worksheets.Add("Summary"), d);
        ClaimsSheet(wb.Worksheets.Add("Claims"), d);
        CollectionsSheet(wb.Worksheets.Add("Collections"), d);
        DenialsSheet(wb.Worksheets.Add("Denials"), d);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void SummarySheet(IXLWorksheet ws, ReportData d)
    {
        var t = d.Reconciliation.Totals;
        ws.Cell(1, 1).Value = "ClaimsDesk report";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Cell(2, 1).Value = $"Claims received {ReportText.Range(d.Filter)} · {d.PayerName}";
        ws.Cell(3, 1).Value = $"Generated {d.GeneratedAt:yyyy-MM-dd HH:mm} UTC · fake demo data";

        var lines = new (string Label, decimal? Money, int? Count)[]
        {
            ("Claims", null, t.Claims),
            ("Billed", t.Billed, null),
            ("Contract adjustments", t.Adjustments, null),
            ("Allowed", t.Allowed, null),
            ("Collected from insurers", t.InsurerPaid, null),
            ("Collected from patients", t.PatientPaid, null),
            ("Patients still owe", t.OpenBalance, null),
            ("Denied, not collected", t.DeniedBilled, null),
            ("Still pending", t.PendingBilled, null),
            ("Claims that need a look", null, t.Checks),
            ("Denied claims in the range", null, d.Denials.Total),
            ("Money collected in the range, insurers", d.Collections.TotalInsurer, null),
            ("Money collected in the range, patients", d.Collections.TotalPatient, null),
        };
        var row = 5;
        foreach (var (label, money, count) in lines)
        {
            ws.Cell(row, 1).Value = label;
            if (money is not null)
            {
                ws.Cell(row, 2).Value = (double)money.Value;
                ws.Cell(row, 2).Style.NumberFormat.Format = MoneyFormat;
            }
            else
            {
                ws.Cell(row, 2).Value = count ?? 0;
            }
            row++;
        }
        ws.Cell(row + 1, 1).Value = "Claims are counted by the day they were received, denials by the day they were denied, collections by the day the money arrived.";
        ws.Column(1).Width = 44;
        ws.Column(2).Width = 18;
    }

    private static void ClaimsSheet(IXLWorksheet ws, ReportData d)
    {
        string[] heads = ["Claim", "Payer", "Status", "Billed", "Allowed", "Insurer paid", "Patient paid", "Patient owes", "Difference", "State"];
        Header(ws, heads);

        var row = 2;
        foreach (var r in d.Reconciliation.Rows)
        {
            ws.Cell(row, 1).Value = r.ClaimNumber;
            ws.Cell(row, 2).Value = r.Payer;
            ws.Cell(row, 3).Value = ReportText.Status(r.Status);
            Money(ws, row, 4, r.Billed);
            if (r.Allowed is not null) Money(ws, row, 5, r.Allowed.Value);
            Money(ws, row, 6, r.InsurerPaid);
            Money(ws, row, 7, r.PatientPaid);
            Money(ws, row, 8, r.OpenBalance);
            Money(ws, row, 9, r.Difference);
            ws.Cell(row, 10).Value = r.State;
            row++;
        }
        if (d.Reconciliation.ClaimCount > d.Reconciliation.Rows.Count)
            ws.Cell(row + 1, 1).Value = $"Showing the first {d.Reconciliation.Rows.Count} of {d.Reconciliation.ClaimCount} claims, problems first.";

        Widths(ws, 16, 26, 14, 14, 14, 14, 14, 14, 14, 16);
        Finish(ws, heads.Length, row - 1);
    }

    private static void CollectionsSheet(IXLWorksheet ws, ReportData d)
    {
        string[] heads = ["Day", "From insurers", "From patients", "Total"];
        Header(ws, heads);

        var row = 2;
        foreach (var day in d.Collections.PerDay)
        {
            ws.Cell(row, 1).Value = day.Day.ToDateTime(TimeOnly.MinValue);
            ws.Cell(row, 1).Style.NumberFormat.Format = DateFormat;
            Money(ws, row, 2, day.Insurer);
            Money(ws, row, 3, day.Patient);
            Money(ws, row, 4, day.Insurer + day.Patient);
            row++;
        }

        // Second table, to the right: the same money by payer.
        ws.Cell(1, 6).Value = "Payer";
        ws.Cell(1, 7).Value = "From insurers";
        ws.Cell(1, 8).Value = "From patients";
        ws.Cell(1, 9).Value = "Total";
        StyleHeader(ws.Range(1, 6, 1, 9));
        var p = 2;
        foreach (var payer in d.Collections.ByPayer)
        {
            ws.Cell(p, 6).Value = payer.Payer;
            Money(ws, p, 7, payer.Insurer);
            Money(ws, p, 8, payer.Patient);
            Money(ws, p, 9, payer.Insurer + payer.Patient);
            p++;
        }

        Widths(ws, 14, 16, 16, 16, 4, 26, 16, 16, 16);
        ws.SheetView.FreezeRows(1);
    }

    private static void DenialsSheet(IXLWorksheet ws, ReportData d)
    {
        string[] heads = ["Code", "Reason", "Denied claims", "Example claims"];
        Header(ws, heads);

        var row = 2;
        foreach (var g in d.Denials.Reasons)
        {
            ws.Cell(row, 1).Value = g.Code;
            ws.Cell(row, 2).Value = g.Reason;
            ws.Cell(row, 3).Value = g.Count;
            ws.Cell(row, 4).Value = string.Join(", ", g.Claims.Select(c => c.ClaimNumber));
            row++;
        }
        if (row == 2) ws.Cell(2, 1).Value = "No denials in this range.";

        Widths(ws, 12, 48, 16, 60);
        Finish(ws, heads.Length, row - 1);
    }

    // ---- small helpers ----

    private static void Header(IXLWorksheet ws, string[] heads)
    {
        for (var i = 0; i < heads.Length; i++) ws.Cell(1, i + 1).Value = heads[i];
        StyleHeader(ws.Range(1, 1, 1, heads.Length));
    }

    private static void StyleHeader(IXLRange range)
    {
        range.Style.Font.Bold = true;
        range.Style.Fill.BackgroundColor = HeaderFill;
    }

    private static void Money(IXLWorksheet ws, int row, int col, decimal v)
    {
        ws.Cell(row, col).Value = (double)v;
        ws.Cell(row, col).Style.NumberFormat.Format = MoneyFormat;
    }

    private static void Widths(IXLWorksheet ws, params double[] widths)
    {
        for (var i = 0; i < widths.Length; i++) ws.Column(i + 1).Width = widths[i];
    }

    private static void Finish(IXLWorksheet ws, int columns, int lastRow)
    {
        ws.SheetView.FreezeRows(1);
        if (lastRow >= 2) ws.Range(1, 1, lastRow, columns).SetAutoFilter();
    }
}
