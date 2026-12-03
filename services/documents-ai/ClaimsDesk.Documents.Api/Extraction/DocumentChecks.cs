using System.Text.RegularExpressions;

namespace ClaimsDesk.Documents.Api.Extraction;

public static class DocumentChecks
{
    private const string CptPattern = @"^\d{4}[0-9FT]$";                           // same rules as the Claims service
    private const string IcdPattern = @"^[A-Z][0-9][0-9A-Z](\.[0-9A-Z]{1,4})?$";

    public static readonly string[] Fields =
        ["patientName", "dateOfBirth", "memberId", "payerName", "dateOfService", "lines", "billedAmount", "allowedAmount", "paidAmount", "status"];

    // threshold null = ignore confidence (used when a person has already corrected the values)
    public static List<string> Run(ExtractedClaim c, double? threshold, DateOnly today)
    {
        var r = new List<string>();
        if (c.SuspiciousInstructions) r.Add("The document contains text that tries to instruct the AI.");
        if (string.IsNullOrWhiteSpace(c.Patient?.MemberId)) r.Add("Member id is missing.");
        if (string.IsNullOrWhiteSpace(c.Patient?.LastName)) r.Add("Patient name is missing.");
        if (c.DateOfService is null) r.Add("Date of service is missing.");
        else if (c.DateOfService > today) r.Add("Date of service is in the future.");
        if (c.Patient?.DateOfBirth is { } dob && c.DateOfService is { } dos && dob >= dos)
            r.Add("Date of birth isn't before the date of service.");

        var lines = c.Lines ?? [];
        if (lines.Count == 0) r.Add("No service lines were found.");
        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            var n = i + 1;
            if (l.CptCode is null || !Regex.IsMatch(l.CptCode, CptPattern, RegexOptions.IgnoreCase))
                r.Add($"Line {n}: the CPT code isn't valid.");
            if (l.IcdCodes is not { Length: > 0 } || l.IcdCodes.Any(code => !Regex.IsMatch(code, IcdPattern, RegexOptions.IgnoreCase)))
                r.Add($"Line {n}: ICD-10 codes are missing or invalid.");
            if (l.Units is null or < 1) r.Add($"Line {n}: units are missing.");
            if (l.ChargeAmount is null or <= 0) r.Add($"Line {n}: the charge is missing.");
        }

        var lineTotal = lines.Sum(l => (l.ChargeAmount ?? 0) * (l.Units ?? 0));
        if (c.BilledAmount is null) r.Add("The billed total is missing.");
        else if (Math.Abs(lineTotal - c.BilledAmount.Value) > 0.01m)
            r.Add($"The lines add up to {lineTotal:0.00} but the billed total says {c.BilledAmount:0.00}.");
        if (c.AllowedAmount > c.BilledAmount) r.Add("Allowed is more than billed.");

        var paid = c.PaidAmount ?? 0;
        switch (c.Status)
        {
            case "Paid":
                if (c.AllowedAmount is null || c.PaidAmount is null) r.Add("Allowed or paid amount is missing.");
                else if (paid != c.AllowedAmount) r.Add("Status is Paid but paid isn't equal to allowed.");
                break;
            case "PartiallyPaid":
                if (c.AllowedAmount is null || c.PaidAmount is null) r.Add("Allowed or paid amount is missing.");
                else if (paid <= 0 || paid >= c.AllowedAmount) r.Add("Status is PartiallyPaid but the amounts don't show that.");
                break;
            case "Denied":
                if (paid != 0) r.Add("Status is Denied but a payment is shown.");
                if (string.IsNullOrWhiteSpace(c.DenialReason)) r.Add("The claim is denied without a reason code.");
                break;
            default:
                r.Add("Status isn't one of Paid, PartiallyPaid or Denied.");
                break;
        }

        if (threshold is { } t)
            foreach (var field in Fields)
                if (c.Confidence is null || !c.Confidence.TryGetValue(field, out var score) || score < t)
                    r.Add($"Low AI confidence on {field}.");
        return r;
    }
}