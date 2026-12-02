using ClaimsDesk.Claims.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Claims.Api.Data;

public sealed class ClaimsDb(DbContextOptions<ClaimsDb> options) : DbContext(options)
{
    public DbSet<Payer> Payers => Set<Payer>();
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<InsuranceClaim> Claims => Set<InsuranceClaim>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema("claims");
        b.Entity<Payer>(e => { e.ToTable("payers"); e.HasIndex(p => p.PayerCode).IsUnique(); });
        b.Entity<Patient>(e => { e.ToTable("patients"); e.HasIndex(p => p.MemberId).IsUnique(); });
        b.Entity<InsuranceClaim>(e =>
        {
            e.ToTable("claims");
            e.HasIndex(c => c.ClaimNumber).IsUnique();
            e.HasIndex(c => new { c.Status, c.DateOfService });
            e.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(c => c.BilledAmount).HasPrecision(12, 2);
            e.Property(c => c.AllowedAmount).HasPrecision(12, 2);
            e.Property(c => c.PaidAmount).HasPrecision(12, 2);
        });
    }
}