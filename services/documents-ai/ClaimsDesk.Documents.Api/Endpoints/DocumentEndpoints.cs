using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using ClaimsDesk.Documents.Api.Data;
using ClaimsDesk.Documents.Api.Extraction;
using ClaimsDesk.Documents.Api.Storage;
using ClaimsDesk.Shared.Audit;
using ClaimsDesk.Shared.Auth;
using ClaimsDesk.Shared.Text;
using Microsoft.EntityFrameworkCore;
using ClaimsDesk.Documents.Api.Intake;

namespace ClaimsDesk.Documents.Api.Endpoints;

public static class DocumentEndpoints
{
    public static void MapDocumentEndpoints(this WebApplication app)
    {
        var docs = app.MapGroup("/api/documents").RequireAuthorization(Policies.Edit);
        docs.MapPost("", Upload).DisableAntiforgery();       // token-authenticated API: no cookie, so no CSRF form token
        docs.MapGet("", List);
        docs.MapGet("/{id:guid}", Get);
        docs.MapGet("/{id:guid}/file", GetFile);
        docs.MapPost("/{id:guid}/approve", Approve);
    }

    private static Task<IResult> Upload(IFormFile? file, DocumentIntake intake, ClaimsPrincipal user, CancellationToken ct) =>
    intake.IngestFileAsync(file, "upload", user.FindFirstValue("email") ?? "unknown",
        user.FindFirstValue("sub"), user.FindFirstValue("email"), ct);

    private static async Task<IResult> List(DocumentsDb db, string? status, CancellationToken ct)
    {
        var q = db.Documents.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(d => d.Status == status);
        var items = await q.OrderByDescending(d => d.UploadedAt).Take(100)
            .Select(d => new { d.Id, d.OriginalFileName, d.Status, d.ClaimId, d.UploadedAt, d.UploadedBy, d.ReviewReasons })
            .ToListAsync(ct);
        return Results.Ok(items.Select(d => new
        {
            d.Id, d.OriginalFileName, d.Status, d.ClaimId, d.UploadedAt, d.UploadedBy,
            reviewReasons = d.ReviewReasons?.Split('\n') ?? []
        }));
    }

    private static async Task<IResult> Get(Guid id, DocumentsDb db, IAuditLog audit, CancellationToken ct)
    {
        var d = await db.Documents.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (d is null) return Results.NotFound();
        await audit.WriteAsync("View", "Document", id.ToString());
        return Results.Ok(new
        {
            d.Id, d.OriginalFileName, d.ContentType, d.SizeBytes, d.Status, d.Source, d.ClaimId, d.UploadedAt, d.UploadedBy,
            d.AiModel, d.InputTokens, d.OutputTokens, d.ProcessingMs, d.ReviewedBy, d.ReviewedAt,
            reviewReasons = Reasons(d),
            extraction = d.ExtractionJson is null ? null
                : JsonSerializer.Deserialize<ExtractedClaim>(d.ExtractionJson, DocumentExtractor.JsonOptions)
        });
    }

    private static async Task<IResult> GetFile(Guid id, DocumentsDb db, FileStore store, IAuditLog audit,
        ILoggerFactory logs, CancellationToken ct)
    {
        var d = await db.Documents.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (d is null) return Results.NotFound();
        var bytes = await store.ReadAsync(d.StoredFileName, ct);
        if (Convert.ToHexString(SHA256.HashData(bytes)) != d.Sha256)                 // HIPAA integrity check on every read
        {
            logs.CreateLogger("ClaimsDesk.Integrity").LogError("Integrity check failed for document {DocumentId}", id);
            return Results.Problem("This file failed its integrity check and can't be shown.", statusCode: StatusCodes.Status500InternalServerError);
        }
        await audit.WriteAsync("ViewFile", "Document", id.ToString());
        return Results.File(bytes, d.ContentType);                                    // no file name: it may contain a patient's name
    }

    private static async Task<IResult> Approve(Guid id, ExtractedClaim corrected, DocumentsDb db, DocumentProcessor processor,
        IAuditLog audit, ClaimsPrincipal user, CancellationToken ct)
    {
        var d = await db.Documents.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (d is null) return Results.NotFound();
        if (d.Status != DocumentStatus.NeedsReview)
            return Results.Problem($"Only documents waiting for review can be approved; this one is {StatusText.Label(d.Status)}.", statusCode: StatusCodes.Status409Conflict);

        var reasons = await processor.ApproveAsync(d, corrected, user.FindFirstValue("email") ?? "unknown", ct);
        if (reasons.Count > 0) return Results.ValidationProblem(new Dictionary<string, string[]> { ["claim"] = [.. reasons] });

        await audit.WriteAsync("Approve", "Document", id.ToString(), $"claim {d.ClaimId}");
        return Results.Ok(new { d.Id, d.Status, d.ClaimId });
    }

    private static string[] Reasons(Document d) => d.ReviewReasons?.Split('\n') ?? [];
}