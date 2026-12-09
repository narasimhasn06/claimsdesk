namespace ClaimsDesk.Documents.Api.Data;

public sealed class AssistantConversation
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string UserId { get; set; } = "";
    public string Title { get; set; } = "";              // encrypted at rest
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<AssistantMessage> Messages { get; set; } = [];
}

public sealed class AssistantMessage
{
    public long Id { get; set; }
    public Guid ConversationId { get; set; }
    public AssistantConversation Conversation { get; set; } = null!;
    public string Role { get; set; } = "";               // "user" or "assistant"
    public string Content { get; set; } = "";            // encrypted at rest
    public string? Outcome { get; set; }                 // assistant rows: Answered, Refused, Unverified
    public string? Citations { get; set; }               // JSON: [{ClaimNumber, ClaimId}]
    public string? Tools { get; set; }                   // comma separated tool names, for the audit trail
    public long InputTokens { get; set; }
    public long OutputTokens { get; set; }
    public long Milliseconds { get; set; }
    public DateTime At { get; set; }
}
