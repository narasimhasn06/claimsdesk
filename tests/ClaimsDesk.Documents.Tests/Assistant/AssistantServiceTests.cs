using System.Text.Json;
using ClaimsDesk.Documents.Api.Ai;
using ClaimsDesk.Documents.Api.Assistant;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static ClaimsDesk.Documents.Tests.Assistant.ScriptedChat;

namespace ClaimsDesk.Documents.Tests.Assistant;

public class AssistantServiceTests
{
    private static AssistantService Build(ScriptedChat chat, FixtureClaims claims) =>
        new(chat, claims, Options.Create(new AssistantOptions()),
            Options.Create(new AiOptions { TimeoutSeconds = 5 }), NullLogger<AssistantService>.Instance);

    private static Task<AskResult> Ask(AssistantService s, string question, IReadOnlyList<HistoryItem>? history = null) =>
        s.AskAsync(question, history ?? [], FixtureClaims.Today, CancellationToken.None);

    /// <summary>Everything the model was shown, as one string: tool results reach it as text messages.</summary>
    private static string ToolResults(ScriptedChat chat) =>
        string.Join("\n", chat.Received.SelectMany(m => m).Select(m => m.Text));

    [Fact]
    public async Task A_grounded_answer_comes_back_with_citations_and_the_tool_used()
    {
        var chat = new ScriptedChat(
            Call("search_claims", new() { ["status"] = "Denied" }),
            Say("3 claims are denied, for example CLM-2026-00003."));
        var r = await Ask(Build(chat, new FixtureClaims()), "Which claims are denied?");

        Assert.Equal(AssistantOutcome.Answered, r.Outcome);
        Assert.Equal(new[] { "search_claims" }, r.Tools);
        var cite = Assert.Single(r.Citations);
        Assert.Equal("CLM-2026-00003", cite.ClaimNumber);
        Assert.Equal(3, cite.ClaimId);
    }

    [Fact]
    public async Task A_claim_number_the_model_invents_is_never_shown()
    {
        var chat = new ScriptedChat(
            Call("search_claims", new() { ["status"] = "Denied" }),
            Say("Claim CLM-2026-00999 is denied."));
        var r = await Ask(Build(chat, new FixtureClaims()), "Which claims are denied?");

        Assert.Equal(AssistantOutcome.Unverified, r.Outcome);
        Assert.Equal(AssistantPolicy.UnverifiedText, r.Answer);
        Assert.Empty(r.Citations);
    }

    [Fact]
    public async Task An_answer_with_no_lookup_is_refused()
    {
        var chat = new ScriptedChat(Say("The capital of France is Paris."));
        var r = await Ask(Build(chat, new FixtureClaims()), "What is the capital of France?");

        Assert.Equal(AssistantOutcome.Refused, r.Outcome);
        Assert.Equal(AssistantPolicy.Refusal, r.Answer);
    }

    [Fact]
    public async Task Patient_identity_diagnoses_and_staff_notes_never_reach_the_model()
    {
        var chat = new ScriptedChat(
            Call("get_claim", new() { ["claimNumber"] = "CLM-2026-00002" }),
            Say("Claim CLM-2026-00002 is denied: CO-97 bundled service."));
        var r = await Ask(Build(chat, new FixtureClaims()), "Tell me about CLM-2026-00002.");

        Assert.Equal(AssistantOutcome.Answered, r.Outcome);
        var seen = ToolResults(chat);
        Assert.Contains("CO-97 bundled service", seen);          // the useful part is there
        Assert.DoesNotContain("Quimby", seen);
        Assert.DoesNotContain("Zelda", seen);
        Assert.DoesNotContain("ICD-ZZ9", seen);
        Assert.DoesNotContain("staff.secret", seen);
        Assert.DoesNotContain("internal note secret", seen);
        Assert.DoesNotContain("1980", seen);
    }

    [Fact]
    public async Task An_unknown_status_is_rejected_before_any_claims_call()
    {
        var claims = new FixtureClaims();
        var chat = new ScriptedChat(
            Call("search_claims", new() { ["status"] = "Bogus" }),
            Say("I could not use that status."));
        await Ask(Build(chat, claims), "Show me bogus claims");

        Assert.Empty(claims.Requests);
        Assert.Contains("Unknown status", ToolResults(chat));
    }

    [Fact]
    public async Task The_payer_name_is_resolved_and_only_ten_rows_are_asked_for()
    {
        var claims = new FixtureClaims();
        var chat = new ScriptedChat(
            Call("search_claims", new() { ["payer"] = "aetna" }),
            Say("Done."));
        await Ask(Build(chat, claims), "Aetna claims?");

        Assert.Contains(claims.Requests, p => p.StartsWith("api/payers"));
        Assert.Contains(claims.Requests, p => p.StartsWith("api/claims?") && p.Contains("payerId=1") && p.Contains("pageSize=10"));
    }

    [Fact]
    public async Task A_provider_failure_becomes_unavailable_and_leaks_nothing()
    {
        var chat = new ScriptedChat(new HttpRequestException("boom: https://secret.example"));
        var r = await Ask(Build(chat, new FixtureClaims()), "Which claims are denied?");

        Assert.Equal(AssistantOutcome.Unavailable, r.Outcome);
        Assert.Equal(AssistantPolicy.UnavailableText, r.Answer);
        Assert.DoesNotContain("secret", r.Answer);
    }

    [Fact]
    public async Task Earlier_messages_are_sent_but_at_most_the_configured_number()
    {
        var history = Enumerable.Range(1, 10).Select(i => new HistoryItem(i % 2 == 0 ? "assistant" : "user", $"message {i}")).ToList();
        var chat = new ScriptedChat(Say("x"));
        await Ask(Build(chat, new FixtureClaims()), "and the second one?", history);

        var sent = chat.Received[0];
        Assert.Equal(1 + 6 + 1, sent.Count);                      // system + 6 history + the new question
        Assert.Equal("message 10", sent[^2].Text);
    }

    [Theory]
    [InlineData("api/auth/users")]
    [InlineData("api/claims/../auth/users")]
    [InlineData("api/claims//x")]
    [InlineData("api/claims/%2e%2e/auth")]
    [InlineData("admin")]
    public async Task The_reader_refuses_any_path_outside_claims_and_payers(string path)
    {
        var reader = new ClaimsReader(new HttpClient(), new Microsoft.AspNetCore.Http.HttpContextAccessor());
        await Assert.ThrowsAsync<InvalidOperationException>(() => reader.GetAsync(path, CancellationToken.None));
    }
}
