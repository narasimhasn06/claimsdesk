namespace ClaimsDesk.Shared.Text;

/// <summary>Plain-English status names, the same words the web app shows (web/src/lib/format.ts).
/// Audit rows and logs keep the raw enum names; only text meant for people goes through this.</summary>
public static class StatusText
{
    private static readonly Dictionary<string, string> Labels = new(StringComparer.OrdinalIgnoreCase)
    {
        // claims
        ["Submitted"] = "Submitted",
        ["InReview"] = "In review",
        ["Paid"] = "Paid",
        ["PartiallyPaid"] = "Partly paid",
        ["Denied"] = "Denied",
        // documents
        ["Processing"] = "Reading",
        ["NeedsReview"] = "Needs review",
        ["Imported"] = "Imported",
    };

    /// <summary>The label for a raw status name; an unknown name comes back unchanged, null as "".</summary>
    public static string Label(string? status) =>
        status is null ? "" : Labels.TryGetValue(status, out var label) ? label : status;

    public static string Label<T>(T status) where T : struct, Enum => Label(status.ToString());
}
