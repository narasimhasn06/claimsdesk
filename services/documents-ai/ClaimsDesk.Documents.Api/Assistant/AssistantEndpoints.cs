using System.Security.Claims;
using System.Text.Json;
using ClaimsDesk.Documents.Api.Data;
using ClaimsDesk.Shared.Audit;
using ClaimsDesk.Shared.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClaimsDesk.Documents.Api.Assistant;

public sealed record AskRequest(string? Question, Guid? ConversationId);

public static class AssistantEndpoints
{
    private static readonly string[] Suggestions =
    [
        "What are the top denial reasons this month?",
        "Which claims are denied?",
        "How much did Aetna pay so far?",
        "Which claims need a check or have a patient balance?",
        "How much did we collect in the last 30 days?",
        "Show me the status of the most recent claims."
    ];

    public static IEndpointRouteBuilder MapAssistantEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/assistant").RequireAuthorization(Policies.Read);

        g.MapPost("/ask", Ask);
        g.MapGet("/suggestions", () => Results.Ok(Suggestions));
        g.MapGet("/usage", Usage);
        g.MapGet("/conversations", ListConversations);
        g.MapGet("/conversations/{id:guid}", GetConversation);
        g.MapDelete("/conversations/{id:guid}", DeleteConversation);
        return app;
    }

    private static string UserId(ClaimsPrincipal user) =>
        user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    private static string? Email(ClaimsPrincipal user) =>
        user.FindFirstValue("email") ?? user.FindFirstValue(ClaimTypes.Email);

    private static async Task<IResult> Ask(
        AskRequest req, ClaimsPrincipal user, DocumentsDb db, AssistantService assistant,
        IOptions<AssistantOptions> options, IAuditLog audit, CancellationToken ct)
    {
        var o = options.Value;
        var uid = UserId(user);
        if (uid.Length == 0) return Results.Unauthorized();
        if (!o.Enabled) return Results.Problem("The assistant is turned off.", statusCode: 503);

        var invalid = AssistantPolicy.CheckQuestion(req.Question, o.MaxQuestionChars);
        if (invalid is not null) return Results.BadRequest(new { error = invalid });
        var question = req.Question!.Trim();

        // Limits: per person per minute, per person per day, everyone per day.
        var now = DateTime.UtcNow;
        var dayStart = now.Date;
        var asked = db.AssistantMessages.Where(m => m.Role == "user");
        if (await asked.CountAsync(m => m.Conversation.UserId == uid && m.At > now.AddMinutes(-1), ct) >= o.QuestionsPerUserPerMinute)
            return Results.Json(new { error = "Too many questions in a minute. Please wait a little." }, statusCode: 429);
        var email = Email(user);
        var demo = AssistantPolicy.IsDemo(email, o);
        var perDay = AssistantPolicy.DailyLimit(email, o);
        if (await asked.CountAsync(m => m.Conversation.UserId == uid && m.At >= dayStart, ct) >= perDay)
            return Results.Json(new
            {
                error = demo
                    ? $"The demo account has used today's {perDay} questions. Please try again tomorrow."
                    : "You have reached today's question limit."
            }, statusCode: 429);
        if (await asked.CountAsync(m => m.At >= dayStart, ct) >= o.QuestionsPerDay)
            return Results.Json(new { error = "The assistant has reached its daily limit. Please try again tomorrow." }, statusCode: 429);

        // Every visitor shares the demo account, so its chats are never listed and are deleted after a day.
        if (demo)
            await db.AssistantConversations
                .Where(c => c.UserId == uid && c.UpdatedAt < now.AddHours(-o.DemoChatHours))
                .ExecuteDeleteAsync(ct);

        // Own conversation only. Somebody else's id looks exactly like one that does not exist.
        AssistantConversation? conversation = null;
        var history = new List<HistoryItem>();
        if (req.ConversationId is { } cid)
        {
            conversation = await db.AssistantConversations.FirstOrDefaultAsync(c => c.Id == cid && c.UserId == uid, ct);
            if (conversation is null) return Results.NotFound();
            var recent = await db.AssistantMessages.Where(m => m.ConversationId == cid)
                .OrderByDescending(m => m.At).Take(o.HistoryMessages).ToListAsync(ct);
            history = recent.AsEnumerable().Reverse().Select(m => new HistoryItem(m.Role, m.Content)).ToList();
        }

        var result = await assistant.AskAsync(question, history, DateOnly.FromDateTime(now), ct);
        if (result.Outcome == AssistantOutcome.Unavailable)
            return Results.Json(new { error = result.Answer }, statusCode: 503);       // nothing is stored

        conversation ??= db.AssistantConversations.Add(new AssistantConversation
        {
            UserId = uid,
            Title = AssistantPolicy.Clean(question, 60),
            CreatedAt = now
        }).Entity;
        conversation.UpdatedAt = now;

        conversation.Messages.Add(new AssistantMessage { Role = "user", Content = question, At = now });
        conversation.Messages.Add(new AssistantMessage
        {
            Role = "assistant",
            Content = result.Answer,
            Outcome = result.Outcome.ToString(),
            Citations = JsonSerializer.Serialize(result.Citations),
            Tools = string.Join(',', result.Tools),
            InputTokens = result.InputTokens,
            OutputTokens = result.OutputTokens,
            Milliseconds = result.Milliseconds,
            At = now.AddMilliseconds(1)          // keeps the question before its answer
        });
        await db.SaveChangesAsync(ct);

        // The audit row never holds the question text: it can contain anything a person types.
        await audit.WriteAsync("Ask", "Assistant", conversation.Id.ToString(),
            $"outcome={result.Outcome}; tools={string.Join('+', result.Tools)}; " +
            $"claims={string.Join('+', result.Citations.Select(c => c.ClaimId))}; questionChars={question.Length}");

        return Results.Ok(new
        {
            conversationId = conversation.Id,
            answer = result.Answer,
            outcome = result.Outcome.ToString(),
            citations = result.Citations,
            tools = result.Tools
        });
    }

    private static async Task<IResult> ListConversations(
        ClaimsPrincipal user, DocumentsDb db, IOptions<AssistantOptions> options, CancellationToken ct)
    {
        if (AssistantPolicy.IsDemo(Email(user), options.Value))
            return Results.Ok(Array.Empty<object>());                 // one shared login: never show one visitor's chats to the next

        var uid = UserId(user);
        var rows = await db.AssistantConversations.Where(c => c.UserId == uid)
            .OrderByDescending(c => c.UpdatedAt).Take(30).ToListAsync(ct);
        return Results.Ok(rows.Select(c => new { id = c.Id, title = c.Title, updatedAt = c.UpdatedAt }));
    }

    private static async Task<IResult> Usage(
        ClaimsPrincipal user, DocumentsDb db, IOptions<AssistantOptions> options, CancellationToken ct)
    {
        var o = options.Value;
        var uid = UserId(user);
        var email = Email(user);
        var dayStart = DateTime.UtcNow.Date;
        var used = await db.AssistantMessages.CountAsync(
            m => m.Role == "user" && m.Conversation.UserId == uid && m.At >= dayStart, ct);
        return Results.Ok(new
        {
            usedToday = used,
            limitToday = AssistantPolicy.DailyLimit(email, o),
            historyKept = !AssistantPolicy.IsDemo(email, o)
        });
    }

    private static async Task<IResult> GetConversation(Guid id, ClaimsPrincipal user, DocumentsDb db, CancellationToken ct)
    {
        var uid = UserId(user);
        var c = await db.AssistantConversations.FirstOrDefaultAsync(x => x.Id == id && x.UserId == uid, ct);
        if (c is null) return Results.NotFound();
        var messages = await db.AssistantMessages.Where(m => m.ConversationId == id).OrderBy(m => m.At).ToListAsync(ct);
        return Results.Ok(new
        {
            id = c.Id,
            title = c.Title,
            messages = messages.Select(m => new
            {
                role = m.Role,
                text = m.Content,
                outcome = m.Outcome,
                citations = m.Citations is null
                    ? new List<CitedClaim>()
                    : JsonSerializer.Deserialize<List<CitedClaim>>(m.Citations) ?? [],
                at = m.At
            })
        });
    }

    private static async Task<IResult> DeleteConversation(Guid id, ClaimsPrincipal user, DocumentsDb db, CancellationToken ct)
    {
        var uid = UserId(user);
        var c = await db.AssistantConversations.FirstOrDefaultAsync(x => x.Id == id && x.UserId == uid, ct);
        if (c is null) return Results.NotFound();
        db.AssistantConversations.Remove(c);                  // its messages go with it (cascade)
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}
