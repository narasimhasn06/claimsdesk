using Microsoft.EntityFrameworkCore;
using ClaimsDesk.Shared.Data; 

namespace ClaimsDesk.Documents.Api.Data;

public sealed class Document
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string OriginalFileName { get; set; } = "";
    public string StoredFileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public string Sha256 { get; set; } = "";       // integrity check (HIPAA)
    public string Status { get; set; } = "Uploaded";
    public string UploadedBy { get; set; } = "";
    public DateTime UploadedAt { get; set; }
}

public sealed class DocumentsDb(DbContextOptions<DocumentsDb> options) : DbContext(options)
{
    public DbSet<Document> Documents => Set<Document>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema("documents");
        b.AddOpsTables();
        b.Entity<Document>(e =>
        {
            e.ToTable("documents");
            e.Property(d => d.Sha256).HasMaxLength(64);
            e.Property(d => d.Status).HasMaxLength(30);
            e.HasIndex(d => d.UploadedAt);
        });
    }
}