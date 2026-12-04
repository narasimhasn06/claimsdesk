using ClaimsDesk.Shared.Data;
using ClaimsDesk.Shared.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ClaimsDesk.Documents.Api.Data;

public static class DocumentStatus
{
    public const string Processing = "Processing";
    public const string NeedsReview = "NeedsReview";
    public const string Imported = "Imported";
}

public sealed class Document
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string OriginalFileName { get; set; } = "";   // encrypted: file names often contain patient names
    public string StoredFileName { get; set; } = "";     // random, chosen by us
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public string Sha256 { get; set; } = "";             // integrity check (HIPAA)
    public string Status { get; set; } = DocumentStatus.Processing;
    public string Source { get; set; } = "upload";       // upload; email and folder come on Day 5
    public string UploadedBy { get; set; } = "";
    public DateTime UploadedAt { get; set; }
    public string? ExtractionJson { get; set; }          // encrypted: the AI's reading of the document
    public string? ReviewReasons { get; set; }           // one per line, never patient details
    public int? ClaimId { get; set; }
    public string? AiModel { get; set; }
    public long InputTokens { get; set; }
    public long OutputTokens { get; set; }
    public int ProcessingMs { get; set; }
    public string? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
}

public sealed class StoredFile
{
    public string Name { get; set; } = "";
    public byte[] Content { get; set; } = [];   // already encrypted by FileStore
}


public sealed class DocumentsDb(DbContextOptions<DocumentsDb> options, FieldCipher cipher) : DbContext(options)
{
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();
       
    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema("documents");
        b.AddOpsTables();

        var encrypted = new ValueConverter<string, string>(v => cipher.Encrypt(v), v => cipher.Decrypt(v));
        b.Entity<Document>(e =>
        {
            e.ToTable("documents");
            e.Property(d => d.OriginalFileName).HasConversion(encrypted);
            e.Property(d => d.ExtractionJson).HasConversion((ValueConverter)encrypted);   // nullable column: EF never passes null to the converter
            e.Property(d => d.Sha256).HasMaxLength(64);
            e.HasIndex(d => d.Sha256).IsUnique();
            e.Property(d => d.Status).HasMaxLength(30);
            e.HasIndex(d => new { d.Status, d.UploadedAt });
            e.Property(d => d.Source).HasMaxLength(20);
            e.Property(d => d.AiModel).HasMaxLength(80);
            e.Property(d => d.ReviewReasons).HasMaxLength(4000);
        });
        b.Entity<StoredFile>(e =>
        {
            e.ToTable("stored_files");
            e.HasKey(f => f.Name);
            e.Property(f => f.Name).HasMaxLength(64);
        });
    }
}