using ClaimsDesk.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Payments.Api.Data;

public sealed class PaymentLink
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public int ClaimId { get; set; }
    public int PatientId { get; set; }
    public string ReferenceId { get; set; } = "";
    public string? ProviderLinkId { get; set; }
    public string? ShortUrl { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    public string Status { get; set; } = "created";      // created, paid, expired, cancelled, error
    public string? ErrorCode { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class CollectedPayment
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid PaymentLinkId { get; set; }
    public int ClaimId { get; set; }
    public string ProviderPaymentId { get; set; } = "";
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    public DateTime PaidAt { get; set; }
}

public sealed class WebhookEvent
{
    public string EventId { get; set; } = "";
    public string Type { get; set; } = "";
    public DateTime ReceivedAt { get; set; }
}

public sealed class PaymentsDb(DbContextOptions<PaymentsDb> options) : DbContext(options)
{
    public DbSet<PaymentLink> Links => Set<PaymentLink>();
    public DbSet<CollectedPayment> Payments => Set<CollectedPayment>();
    public DbSet<WebhookEvent> Events => Set<WebhookEvent>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema("payments");
        b.AddOpsTables();
        b.Entity<PaymentLink>(e =>
        {
            e.ToTable("payment_links");
            e.Property(x => x.ReferenceId).HasMaxLength(40);
            e.Property(x => x.ProviderLinkId).HasMaxLength(64);
            e.Property(x => x.ShortUrl).HasMaxLength(300);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.ErrorCode).HasMaxLength(60);
            e.Property(x => x.CreatedBy).HasMaxLength(256);
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.HasIndex(x => x.ReferenceId).IsUnique();
            e.HasIndex(x => x.ProviderLinkId).IsUnique();
            e.HasIndex(x => x.ClaimId);
        });
        b.Entity<CollectedPayment>(e =>
        {
            e.ToTable("collected_payments");
            e.Property(x => x.ProviderPaymentId).HasMaxLength(64);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.HasIndex(x => x.ProviderPaymentId).IsUnique();     // the second "once"
            e.HasIndex(x => x.ClaimId);
        });
        b.Entity<WebhookEvent>(e =>
        {
            e.ToTable("webhook_events");
            e.HasKey(x => x.EventId);                            // the first "once"
            e.Property(x => x.EventId).HasMaxLength(100);
            e.Property(x => x.Type).HasMaxLength(60);
        });
    }
}