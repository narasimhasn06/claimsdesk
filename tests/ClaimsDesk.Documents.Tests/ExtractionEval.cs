using System.ClientModel;
using System.Text;
using System.Text.Json;
using ClaimsDesk.Documents.Api.Ai;
using ClaimsDesk.Documents.Api.Extraction;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OpenAI;
using Xunit.Abstractions;

namespace ClaimsDesk.Documents.Tests;

public sealed record EvalCase(string File, string Route, string Note, ExtractedClaim Expected);
public sealed record EvalSet(string[] KnownMemberIds, List<EvalCase> Cases);

public sealed class ExtractionEval(ITestOutputHelper output)
{
    private static readonly string[] Fields =
        ["firstName", "lastName", "dateOfBirth", "memberId", "payerName", "dateOfService",
         "status", "denialReason", "lines", "billedAmount", "allowedAmount", "paidAmount"];

    [Fact]
    public async Task Evaluation_set()
    {
        var key = Environment.GetEnvironmentVariable("AI__ApiKey");
        if (string.IsNullOrWhiteSpace(key)) { output.WriteLine("AI__ApiKey isn't set, so the evaluation was skipped."); return; }

        var ai = new AiOptions { ApiKey = key };
        if (Environment.GetEnvironmentVariable("AI__Endpoint") is { Length: > 0 } endpoint) ai.Endpoint = endpoint;
        if (Environment.GetEnvironmentVariable("AI__Model") is { Length: > 0 } model) ai.Model = model;
        var chat = new OpenAIClient(new ApiKeyCredential(ai.ApiKey), new OpenAIClientOptions { Endpoint = new Uri(ai.Endpoint) })
            .GetChatClient(ai.Model).AsIChatClient();
        var extractor = new DocumentExtractor(chat, Options.Create(ai), NullLogger<DocumentExtractor>.Instance);

        var folder = FindEvalFolder();
        var set = JsonSerializer.Deserialize<EvalSet>(
            await File.ReadAllTextAsync(Path.Combine(folder, "expected.json")), DocumentExtractor.JsonOptions)!;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var report = new StringBuilder()
            .AppendLine($"# Extraction evaluation, {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC").AppendLine()
            .AppendLine($"Model `{ai.Model}`, review threshold {ai.ReviewThreshold}.").AppendLine()
            .AppendLine("| File | Case | Fields right | Route expected | Route actual | Tokens in/out | Time | Review reasons |")
            .AppendLine("| --- | --- | --- | --- | --- | --- | --- | --- |");

        int fieldsRight = 0, fieldsTotal = 0, routesRight = 0;
        long tokens = 0;
        var times = new List<int>();
        foreach (var c in set.Cases)
        {
            var bytes = await File.ReadAllBytesAsync(Path.Combine(folder, "docs", c.File));
            var result = await extractor.ExtractAsync(bytes, DocumentText.DetectContentType(bytes)!, CancellationToken.None);
            List<string> reasons = result.Claim is null
                ? [result.Error ?? "no result"]
                : DocumentChecks.Run(result.Claim, ai.ReviewThreshold, today);
            if (result.Claim?.Patient?.MemberId is { } member && !set.KnownMemberIds.Contains(member, StringComparer.OrdinalIgnoreCase))
                reasons.Add("Member id isn't on file.");

            var right = result.Claim is null ? 0 : Fields.Count(f => Same(f, c.Expected, result.Claim));
            var route = reasons.Count == 0 ? "auto" : "review";
            fieldsRight += right;
            fieldsTotal += Fields.Length;
            if (route == c.Route) routesRight++;
            tokens += result.InputTokens + result.OutputTokens;
            times.Add(result.Milliseconds);

            report.AppendLine($"| {c.File} | {c.Note} | {right}/{Fields.Length} | {c.Route} | {route}{(route == c.Route ? "" : " (wrong)")} " +
                              $"| {result.InputTokens}/{result.OutputTokens} | {result.Milliseconds} ms | {string.Join("; ", reasons)} |");
            output.WriteLine($"{c.File}: {right}/{Fields.Length} fields, route {route} (expected {c.Route})");
            await Task.Delay(TimeSpan.FromSeconds(4));        // stay inside free-tier rate limits
        }

        var fieldAccuracy = (double)fieldsRight / fieldsTotal;
        var routeAccuracy = (double)routesRight / set.Cases.Count;
        var median = times.Order().ElementAt(times.Count / 2);
        var summary = $"Field accuracy {fieldAccuracy:P1} ({fieldsRight}/{fieldsTotal}). Routing accuracy {routeAccuracy:P1} " +
                      $"({routesRight}/{set.Cases.Count}). Median time {median} ms. Tokens {tokens:N0}.";
        report.AppendLine().AppendLine($"**{summary}**");
        await File.WriteAllTextAsync(Path.Combine(folder, "results.md"), report.ToString());
        output.WriteLine(summary);

        Assert.True(fieldAccuracy >= 0.8, $"Field accuracy {fieldAccuracy:P1} is below 80%. See tests/eval/results.md.");
    }

    private static bool Same(string field, ExtractedClaim e, ExtractedClaim a) => field switch
    {
        "firstName" => Text(e.Patient?.FirstName, a.Patient?.FirstName),
        "lastName" => Text(e.Patient?.LastName, a.Patient?.LastName),
        "dateOfBirth" => e.Patient?.DateOfBirth == a.Patient?.DateOfBirth,
        "memberId" => Text(e.Patient?.MemberId, a.Patient?.MemberId),
        "payerName" => Text(e.PayerName, a.PayerName),
        "dateOfService" => e.DateOfService == a.DateOfService,
        "status" => Text(e.Status, a.Status),
        "denialReason" => Text(Code(e.DenialReason), Code(a.DenialReason)),
        "lines" => Lines(e.Lines, a.Lines),
        "billedAmount" => e.BilledAmount == a.BilledAmount,
        "allowedAmount" => e.AllowedAmount == a.AllowedAmount,
        "paidAmount" => e.PaidAmount == a.PaidAmount,
        _ => false
    };

    private static bool Text(string? x, string? y) => string.Equals(x?.Trim(), y?.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string? Code(string? reason) => reason?.Trim().Split(' ', ':')[0];      // "CO-50 Not medically..." -> "CO-50"

    private static bool Lines(List<ExtractedLine>? e, List<ExtractedLine>? a) =>
        e is not null && a is not null && e.Count == a.Count && e.Zip(a).All(p =>
            Text(p.First.CptCode, p.Second.CptCode) &&
            p.First.Units == p.Second.Units &&
            p.First.ChargeAmount == p.Second.ChargeAmount &&
            (p.First.IcdCodes ?? []).Select(x => x.ToUpperInvariant()).Order()
                .SequenceEqual((p.Second.IcdCodes ?? []).Select(x => x.ToUpperInvariant()).Order()));

    private static string FindEvalFolder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "eval");
            if (File.Exists(Path.Combine(candidate, "expected.json"))) return candidate;
        }
        throw new DirectoryNotFoundException("tests/eval/expected.json wasn't found.");
    }
}