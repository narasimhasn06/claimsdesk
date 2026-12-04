using System.Security.Cryptography;
using ClaimsDesk.Documents.Api.Ai;
using ClaimsDesk.Documents.Api.Data;
using ClaimsDesk.Documents.Api.Extraction;
using ClaimsDesk.Documents.Api.Storage;
using ClaimsDesk.Shared.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClaimsDesk.Documents.Api.Intake;

public static class IntakeIdentity
{
    public const string Id = "intake";
    public const string Email = "intake@claimsdesk.local";
}

// One way in for every document, whoever sends it: the upload screen, the email inbox or the watched folder.
public sealed class DocumentIntake(DocumentsDb db, FileStore store, DocumentProcessor processor, IAuditLog audit,
    TimeProvider clock, IOptions<AiOptions> ai)
{
    public async Task<IResult> IngestFileAsync(IFormFile? file, string source, string uploadedBy,
        string? actorId, string? actorEmail, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return Results.Problem("Attach the document in a form field called 'file'.", statusCode: StatusCodes.Status400BadRequest);
        if (file.Length > DocumentText.MaxBytes)
            return Results.Problem("Files can be up to 10 MB.", statusCode: StatusCodes.Status413PayloadTooLarge);

        var bytes = new byte[file.Length];
        await using (var stream = file.OpenReadStream()) await stream.ReadExactlyAsync(bytes, ct);
        return await IngestAsync(bytes, Path.GetFileName(file.FileName), source, uploadedBy, actorId, actorEmail, ct);
    }

    private async Task<IResult> IngestAsync(byte[] bytes, string fileName, string source, string uploadedBy,
        string? actorId, string? actorEmail, CancellationToken ct)
    {
        var contentType = DocumentText.DetectContentType(bytes);
        if (contentType is null)
            return Results.Problem("Only PDF, PNG and JPEG files are accepted.", statusCode: StatusCodes.Status415UnsupportedMediaType);

        var sha256 = Convert.ToHexString(SHA256.HashData(bytes));
        var earlier = await db.Documents.Where(d => d.Sha256 == sha256)
            .Select(d => new { d.Id, d.Status, d.ClaimId }).FirstOrDefaultAsync(ct);
        if (earlier is not null)
            return Results.Conflict(new { message = "This file was uploaded before.", earlier.Id, earlier.Status, earlier.ClaimId });

        var now = clock.GetUtcNow().UtcDateTime;
        if (await db.Documents.CountAsync(d => d.UploadedAt >= now.Date, ct) >= ai.Value.MaxDocumentsPerDay)
            return Results.Problem("Today's document limit for this demo is reached. Try again tomorrow.", statusCode: StatusCodes.Status429TooManyRequests);

        var doc = new Document
        {
            OriginalFileName = fileName,
            StoredFileName = await store.SaveAsync(bytes, ct),
            ContentType = contentType,
            SizeBytes = bytes.Length,
            Sha256 = sha256,
            Source = source,
            UploadedBy = uploadedBy,
            UploadedAt = now
        };
        db.Documents.Add(doc);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("Upload", "Document", doc.Id.ToString(), source == "upload" ? null : $"via {source}", actorId, actorEmail);

        await processor.ProcessAsync(doc, bytes, ct);
        await audit.WriteAsync(doc.Status == DocumentStatus.Imported ? "Import" : "SentToReview", "Document", doc.Id.ToString(),
            doc.ClaimId is { } claimId ? $"claim {claimId}" : null, actorId, actorEmail);

        return Results.Created($"/api/documents/{doc.Id}", new
        {
            doc.Id, doc.Status, doc.ClaimId,
            reviewReasons = doc.ReviewReasons?.Split('\n') ?? []
        });
    }
}