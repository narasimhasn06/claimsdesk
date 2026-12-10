using ClaimsDesk.Claims.Api.Domain;
using ClaimsDesk.Shared.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ClaimsDesk.Claims.Api.Data;

/// <summary>
/// The same model as <see cref="ClaimsDb"/>, for MySQL 8.4 through Oracle's MySql.EntityFrameworkCore provider.
/// Its own type only so that it can have its own migrations (Data/MySqlMigrations); the app still asks for ClaimsDb.
/// Chosen at start-up with Database__Provider=MySql.
/// </summary>
public sealed class MySqlClaimsDb(DbContextOptions<MySqlClaimsDb> options, FieldCipher cipher)
    : ClaimsDb(options, cipher)
{
    public const string StampColumn = "ConcurrencyStamp";

    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        base.ConfigureConventions(c);
        // MySQL's datetime has no time zone. Keep microseconds (the audit chain hashes them) and mark values as UTC,
        // so the hash chain and the "O" format match Postgres.
        c.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>().HaveColumnType("datetime(6)");
    }

    // MySQL has no xmin and no rowversion type. A GUID that the app replaces on every save does the same job:
    // EF Core adds "WHERE ConcurrencyStamp = <the value you loaded>" to the UPDATE, so a stale save changes 0 rows.
    protected override void ConfigureRowVersion(EntityTypeBuilder<InsuranceClaim> e)
    {
        e.Ignore(c => c.Version);
        e.Property<Guid>(StampColumn).IsConcurrencyToken();
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // In MySQL a "schema" is a whole database. Keep every table in the database named in the connection string.
        b.HasDefaultSchema(null);

        // MySQL cannot index longtext, so the two indexed codes get a length (as on SQL Server).
        b.Entity<Payer>().Property(p => p.PayerCode).HasMaxLength(32);
        b.Entity<InsuranceClaim>().Property(c => c.ClaimNumber).HasMaxLength(64);

        // Oracle's MySQL reader can't hand back a "date" column as DateOnly (InvalidCastException: DateTime to DateOnly).
        // Read it as DateTime and let EF Core convert; the column stays "date". Only here: DateOfBirth is encrypted text.
        b.Entity<InsuranceClaim>().Property(c => c.DateOfService)
            .HasConversion(new DateOnlyAsDateTimeConverter()).HasColumnType("date");
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        NewStamps();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        NewStamps();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void NewStamps()
    {
        foreach (var e in ChangeTracker.Entries<InsuranceClaim>())      // Entries() runs DetectChanges first
            if (e.State is EntityState.Added or EntityState.Modified)
                e.Property(StampColumn).CurrentValue = Guid.NewGuid();
    }
}

/// <summary>Stores a DateOnly in a MySQL "date" column by reading and writing it as a DateTime at midnight.</summary>
public sealed class DateOnlyAsDateTimeConverter() : ValueConverter<DateOnly, DateTime>(
    d => d.ToDateTime(TimeOnly.MinValue), dt => DateOnly.FromDateTime(dt));

/// <summary>Used only by "dotnet ef" to build MySQL migrations. It never connects.</summary>
public sealed class MySqlClaimsDbFactory : IDesignTimeDbContextFactory<MySqlClaimsDb>
{
    public MySqlClaimsDb CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<MySqlClaimsDb>()
            .UseMySQL("Server=localhost;Database=claimsdesk_design",
                my => my.MigrationsHistoryTable("__EFMigrationsHistory"))
            .Options;
        return new MySqlClaimsDb(options, FieldCipher.Create(new byte[32], new byte[32]));
    }
}
