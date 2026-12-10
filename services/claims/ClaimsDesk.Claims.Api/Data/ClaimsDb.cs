using System.Globalization;
using ClaimsDesk.Claims.Api.Domain;
using ClaimsDesk.Shared.Data;
using ClaimsDesk.Shared.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ClaimsDesk.Claims.Api.Data;

public class ClaimsDb : DbContext
{
    public ClaimsDb(DbContextOptions<ClaimsDb> options, FieldCipher cipher) : this((DbContextOptions)options, cipher) { }

    /// <summary>For provider-specific subclasses such as <see cref="SqlServerClaimsDb"/>.</summary>
    protected ClaimsDb(DbContextOptions options, FieldCipher cipher) : base(options) => Cipher = cipher;

    public FieldCipher Cipher { get; }

    /// <summary>Postgres: the uint Version maps to the built-in xmin column. Other databases override this.</summary>
    protected virtual void ConfigureRowVersion(EntityTypeBuilder<InsuranceClaim> e) => e.Property(c => c.Version).IsRowVersion();
    public DbSet<Payer> Payers => Set<Payer>();
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<InsuranceClaim> Claims => Set<InsuranceClaim>();
    public DbSet<ClaimStatusChange> StatusHistory => Set<ClaimStatusChange>();
    public DbSet<PatientPayment> PatientPayments => Set<PatientPayment>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema("claims");
        b.AddOpsTables();

        var encrypted = new ValueConverter<string, string>(v => Cipher.Encrypt(v), v => Cipher.Decrypt(v));
        var encryptedDate = new ValueConverter<DateOnly, string>(
            v => Cipher.Encrypt(v.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            v => DateOnly.ParseExact(Cipher.Decrypt(v), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None));

        b.Entity<Payer>(e => { e.ToTable("payers"); e.HasIndex(p => p.PayerCode).IsUnique(); });
        b.Entity<Patient>(e =>
        {
            e.ToTable("patients");
            e.Property(p => p.FirstName).HasConversion(encrypted);
            e.Property(p => p.LastName).HasConversion(encrypted);
            e.Property(p => p.MemberId).HasConversion(encrypted);
            e.Property(p => p.DateOfBirth).HasConversion(encryptedDate);
            e.Property(p => p.MemberIdHash).HasMaxLength(64);
            e.HasIndex(p => p.MemberIdHash).IsUnique();
        });
        b.Entity<InsuranceClaim>(e =>
        {
            e.ToTable("claims");
            e.HasIndex(c => c.ClaimNumber).IsUnique();
            e.HasIndex(c => new { c.Status, c.DateOfService });
            e.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(c => c.BilledAmount).HasPrecision(12, 2);
            e.Property(c => c.AllowedAmount).HasPrecision(12, 2);
            e.Property(c => c.PaidAmount).HasPrecision(12, 2);
            ConfigureRowVersion(e);
            e.HasMany(c => c.Lines).WithOne().HasForeignKey(l => l.ClaimId);
            e.HasMany(c => c.History).WithOne().HasForeignKey(h => h.ClaimId);
            e.HasIndex(c => c.SourceDocumentId).IsUnique();
            e.Property(c => c.PatientPaidAmount).HasPrecision(12, 2);
        });
        b.Entity<ClaimLine>(e =>
        {
            e.ToTable("claim_lines");
            e.HasIndex(l => new { l.ClaimId, l.LineNumber }).IsUnique();
            e.Property(l => l.CptCode).HasMaxLength(5);
            e.Property(l => l.IcdCodes).HasMaxLength(40);
            e.Property(l => l.ChargeAmount).HasPrecision(12, 2);
        });
        b.Entity<ClaimStatusChange>(e =>
        {
            e.ToTable("claim_status_history");
            e.Property(h => h.FromStatus).HasConversion<string>().HasMaxLength(20);
            e.Property(h => h.ToStatus).HasConversion<string>().HasMaxLength(20);
            e.Property(h => h.ChangedBy).HasMaxLength(256);
            e.Property(h => h.Note).HasMaxLength(500);
        });
        b.Entity<PatientPayment>(e =>
        {
            e.ToTable("patient_payments");
            e.Property(p => p.PaymentId).HasMaxLength(64);
            e.Property(p => p.Currency).HasMaxLength(3);
            e.Property(p => p.Amount).HasPrecision(12, 2);
            e.HasIndex(p => p.PaymentId).IsUnique();
            e.HasIndex(p => p.ClaimId);
        });
    }
}