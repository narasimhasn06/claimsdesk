namespace ClaimsDesk.Documents.Api.Assistant;

public sealed class AssistantOptions
{
    public const string Section = "Assistant";
    public bool Enabled { get; set; } = true;
    public int MaxQuestionChars { get; set; } = 500;
    public int MaxToolRounds { get; set; } = 4;               // model -> tool -> model loops per question
    public int HistoryMessages { get; set; } = 6;             // earlier messages sent along for follow-ups
    public int MaxOutputTokens { get; set; } = 700;
    public int QuestionsPerUserPerMinute { get; set; } = 6;
    public int QuestionsPerUserPerDay { get; set; } = 40;
    public int QuestionsPerDay { get; set; } = 150;           // everyone together: protects the free-tier AI quota on the public demo
    public string DemoEmail { get; set; } = "demo@summitbilling.test";   // the shared public demo account (empty = no demo rules)
    public int DemoQuestionsPerDay { get; set; } = 20;                    // all demo visitors together
    public int DemoChatHours { get; set; } = 24;                          // demo chats are deleted after this
}
