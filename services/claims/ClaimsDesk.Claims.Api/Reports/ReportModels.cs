using System.Globalization;
using ClaimsDesk.Claims.Api.Domain;

namespace ClaimsDesk.Claims.Api.Reports;

/// <summary>What every report is asked for: a date range (both ends included) and, optionally, one payer.</summary>
public sealed record ReportFilter(DateOnly From, DateOnly To, int? PayerId)
{
    public const int MaxSpanDays = 366;

    public int Days => To.DayNumber - From.DayNumber + 1;
    public DateTime FromUtc => From.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    /// <summary>Null when the range is fine, otherwise the message to send back with a 400.</summary>
    public static string? Check(DateOnly from, DateOnly to)
    {
        if (to < from) return "'to' can't be before 'from'.";
        if (to.DayNumber - from.DayNumber > MaxSpanDays) return "The date range can't be longer than one year.";
        return null;
    }
}

public sealed record ReconData(ReconTotals Totals, List<ReconRow> Rows, int ClaimCount);

public sealed record CollectionsData(int Days, decimal TotalInsurer, decimal TotalPatient,
    List<DayTotal> PerDay, List<PayerTotal> ByPayer);

public sealed record DenialsData(DateOnly From, DateOnly To, int Total, List<DenialGroup> Reasons);

/// <summary>Everything one exported report holds, loaded once so the PDF and the Excel file always agree.</summary>
public sealed record ReportData(ReportFilter Filter, string PayerName, ReconData Reconciliation,
    CollectionsData Collections, DenialsData Denials, DateTime GeneratedAt);

/// <summary>Wording shared by the PDF and the Excel file, so both say the same thing.</summary>
public static class ReportText
{
    public static string Status(ClaimStatus s) => s switch
    {
        ClaimStatus.InReview => "In review",
        ClaimStatus.PartiallyPaid => "Partly paid",
        _ => s.ToString()
    };

    /// <summary>"$1,234.50", "-$10.00". Built by hand so it does not depend on the server's culture data.</summary>
    public static string Money(decimal v) =>
        (v < 0m ? "-$" : "$") + Math.Abs(v).ToString("N2", CultureInfo.InvariantCulture);

    public static string Day(DateOnly d) => d.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    public static string Range(ReportFilter f) => $"{Day(f.From)} to {Day(f.To)}";
}
