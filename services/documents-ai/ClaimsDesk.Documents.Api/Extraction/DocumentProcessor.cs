using System.Text.Json;
using ClaimsDesk.Documents.Api.Ai;
using ClaimsDesk.Documents.Api.Clients;
using ClaimsDesk.Documents.Api.Data;
using Microsoft.Extensions.Options;

namespace ClaimsDesk.Documents.Api.Extraction;

public sealed class DocumentProcessor(DocumentsDb db, DocumentExtractor extractor, ClaimsClient claims,
    IOptions<AiOptions> ai, TimeProvider clock, ILogger<DocumentProcessor> log)
{
    public async Task ProcessAsync(Document doc, byte[] file, CancellationToken ct)
    {
        var result = await extractor.ExtractAsync(file, doc.ContentType, ct);
        doc.AiModel = result.Model;
        doc.InputTokens = result.InputTokens;
        doc.OutputTokens = result.OutputTokens;
        doc.ProcessingMs = result.Milliseconds;

        List<string> reasons = result.Claim is null
            ? [result.Error ?? "Extraction failed."]
            : DocumentChecks.Run(result.Claim, ai.Value.ReviewThreshold, Today());
        if (result.Claim is not null)
        {
            doc.ExtractionJson = JsonSerializer.Serialize(result.Claim, DocumentExtractor.JsonOptions);
            if (reasons.Count == 0)
            {
                var import = await claims.ImportAsync(result.Claim, doc.Id, ct);
                if (import.Ok) doc.ClaimId = import.ClaimId;
                else reasons.Add(import.Problem ?? "The Claims service refused the claim.");
            }
        }
        doc.Status = reasons.Count == 0 ? DocumentStatus.Imported : DocumentStatus.NeedsReview;
        doc.ReviewReasons = reasons.Count == 0 ? null : string.Join('\n', reasons);
        await db.SaveChangesAsync(ct);

        // ids, counts and timings only: never names, amounts or document text
        log.LogInformation("Document {DocumentId}: {Status}, {ReasonCount} review reasons, {Tokens} tokens, {Ms} ms",
            doc.Id, doc.Status, reasons.Count, doc.InputTokens + doc.OutputTokens, doc.ProcessingMs);
    }

    public async Task<List<string>> ApproveAsync(Document doc, ExtractedClaim corrected, string reviewer, CancellationToken ct)
    {
        var reasons = DocumentChecks.Run(corrected with { SuspiciousInstructions = false }, threshold: null, Today());
        if (reasons.Count > 0) return reasons;
        var import = await claims.ImportAsync(corrected, doc.Id, ct);
        if (!import.Ok) return [import.Problem ?? "The Claims service refused the claim."];

        doc.ExtractionJson = JsonSerializer.Serialize(corrected, DocumentExtractor.JsonOptions);
        doc.ClaimId = import.ClaimId;
        doc.Status = DocumentStatus.Imported;
        doc.ReviewReasons = null;
        doc.ReviewedBy = reviewer;
        doc.ReviewedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return [];
    }

    private DateOnly Today() => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
}