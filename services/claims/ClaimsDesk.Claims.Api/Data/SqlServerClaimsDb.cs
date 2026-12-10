using ClaimsDesk.Claims.Api.Domain;
using ClaimsDesk.Shared.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ClaimsDesk.Claims.Api.Data;

/// <summary>
/// The same model as <see cref="ClaimsDb"/>, for SQL Server. It is its own type only so that it can have its own
/// migrations (Data/SqlServerMigrations); the app still asks for ClaimsDb everywhere.
/// Chosen at start-up with Database__Provider=SqlServer.
/// </summary>
public sealed class SqlServerClaimsDb(DbContextOptions<SqlServerClaimsDb> options, FieldCipher cipher)
    : ClaimsDb(options, cipher)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        base.ConfigureConventions(c);
        // SQL Server's datetime2 has no time zone, so values come back as "Unspecified". Every DateTime we store
        // is UTC; saying so on the way out keeps the audit hash chain and the "O" format identical to Postgres.
        c.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    // Postgres uses its built-in xmin column for the uint Version. SQL Server's equivalent is a rowversion
    // column: same job (two people can't overwrite each other), different shape.
    protected override void ConfigureRowVersion(EntityTypeBuilder<InsuranceClaim> e)
    {
        e.Ignore(c => c.Version);
        e.Property<byte[]>("RowVersion").IsRowVersion();
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // SQL Server cannot index nvarchar(max), so the two indexed codes get a length.
        b.Entity<Payer>().Property(p => p.PayerCode).HasMaxLength(32);

        b.Entity<InsuranceClaim>(e =>
        {
            e.Property(c => c.ClaimNumber).HasMaxLength(64);

            // SQL Server refuses two cascade paths to one table (payer -> claims, and payer -> patients -> claims).
            // Nothing in ClaimsDesk deletes payers or patients, so "restrict" changes no behaviour.
            e.HasOne(c => c.Payer).WithMany().HasForeignKey(c => c.PayerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(c => c.Patient).WithMany().HasForeignKey(c => c.PatientId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

/// <summary>Marks every DateTime read from SQL Server as UTC (it is stored as UTC).</summary>
public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

/// <summary>Used only by "dotnet ef" to build SQL Server migrations. It never connects.</summary>
public sealed class SqlServerClaimsDbFactory : IDesignTimeDbContextFactory<SqlServerClaimsDb>
{
    public SqlServerClaimsDb CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SqlServerClaimsDb>()
            .UseSqlServer("Server=localhost;Database=claimsdesk_design;TrustServerCertificate=True",
                sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "claims"))
            .Options;
        return new SqlServerClaimsDb(options, FieldCipher.Create(new byte[32], new byte[32]));
    }
}
