using System.Text.RegularExpressions;

namespace ClaimsDesk.Documents.Api.Assistant;

public enum AssistantOutcome { Answered, Refused, Unverified, Unavailable }

public sealed record Verdict(string Answer, AssistantOutcome Outcome);

public static class AssistantPolicy
{
    public const string RefusalStart = "I can only help with questions about your claims data";
    public const string Refusal = RefusalStart +
        ": claim status, amounts, denial reasons, payers, balances and collections. Please ask about one of those.";
    public const string UnverifiedText =
        "I couldn't verify that answer against the claims data, so I'm not showing it. Please rephrase the question, or open the claim directly.";
    public const string UnavailableText = "The assistant isn't available right now. Please try again in a minute.";

    private static readonly Regex ClaimNumberRx = new(@"CLM-\d{4}-\d{5}", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex FullClaimNumberRx = new(@"^CLM-\d{4}-\d{5}$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Null when the question is fine, otherwise the message to show the person.</summary>
    public static string? CheckQuestion(string? question, int maxChars)
    {
        if (string.IsNullOrWhiteSpace(question)) return "Type a question first.";
        if (question.Trim().Length > maxChars) return $"Please keep the question under {maxChars} characters.";
        return null;
    }

    public static List<string> ClaimNumbersIn(string text) =>
        ClaimNumberRx.Matches(text).Select(m => m.Value.ToUpperInvariant()).Distinct().ToList();

    public static bool IsClaimNumber(string text) => FullClaimNumberRx.IsMatch(text.Trim());

    /// <summary>
    /// Decides what the person sees. A reply with no tool call is never shown (nothing was looked up, so nothing
    /// in it can be checked). A reply that names a claim no tool returned this turn is never shown either.
    /// </summary>
    public static Verdict Check(string? modelText, int toolCalls, IReadOnlyDictionary<string, int> seenClaims)
    {
        var text = (modelText ?? "").Trim();
        if (toolCalls == 0 || text.StartsWith(RefusalStart, StringComparison.OrdinalIgnoreCase))
            return new Verdict(Refusal, AssistantOutcome.Refused);
        if (text.Length == 0)
            return new Verdict(UnverifiedText, AssistantOutcome.Unverified);
        if (ClaimNumbersIn(text).Any(n => !seenClaims.ContainsKey(n)))
            return new Verdict(UnverifiedText, AssistantOutcome.Unverified);
        return new Verdict(text, AssistantOutcome.Answered);
    }

    /// <summary>Text from the database goes to the model on one line, short, with no control characters.</summary>
    public static string Clean(string? value, int max = 120)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var s = new string(value.Where(ch => !char.IsControl(ch)).ToArray()).Trim();
        return s.Length <= max ? s : s[..max];
    }

    /// <summary>True for the shared public demo account, which every visitor signs in as.</summary>
    public static bool IsDemo(string? email, AssistantOptions o) =>
        !string.IsNullOrWhiteSpace(o.DemoEmail)
        && string.Equals(email?.Trim(), o.DemoEmail, StringComparison.OrdinalIgnoreCase);

    /// <summary>Questions this person may ask today: the demo account gets the smaller of the two caps.</summary>
    public static int DailyLimit(string? email, AssistantOptions o) =>
        IsDemo(email, o) ? Math.Min(o.DemoQuestionsPerDay, o.QuestionsPerUserPerDay) : o.QuestionsPerUserPerDay;
}
