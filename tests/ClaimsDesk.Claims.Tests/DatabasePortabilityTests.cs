using System.Data.Common;
using ClaimsDesk.Claims.Api.Data;
using ClaimsDesk.Shared.Audit;
using ClaimsDesk.Shared.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClaimsDesk.Claims.Tests;

/// <summary>No database needed: each provider's migrations must describe the current model exactly.</summary>
public class MigrationsMatchTheModelTests
{
    private static FieldCipher Cipher() => FieldCipher.Create(new byte[32], new byte[32]);

    [Fact]
    public void Postgres_migrations_are_up_to_date()
    {
        var options = new DbContextOptionsBuilder<ClaimsDb>()
            .UseNpgsql("Host=localhost", npg => npg.MigrationsHistoryTable("__EFMigrationsHistory", "claims"))
            .Options;
        using var db = new ClaimsDb(options, Cipher());
        Assert.False(db.Database.HasPendingModelChanges(), "Run: dotnet ef migrations add <Name> --context ClaimsDb");
    }

    [Fact]
    public void SqlServer_migrations_are_up_to_date()
    {
        using var db = new SqlServerClaimsDbFactory().CreateDbContext([]);
        Assert.False(db.Database.HasPendingModelChanges(),
            "Run: dotnet ef migrations add <Name> --context SqlServerClaimsDb --output-dir Data/SqlServerMigrations");
    }

    [Fact]
    public void MySql_migrations_are_up_to_date()
    {
        using var db = new MySqlClaimsDbFactory().CreateDbContext([]);
        Assert.False(db.Database.HasPendingModelChanges(),
            "Run: dotnet ef migrations add <Name> --context MySqlClaimsDb --output-dir Data/MySqlMigrations");
    }

    [Fact]
    public void MySql_view_sql_has_no_schema_and_no_double_quotes()
    {
        var sql = ReportViewSql.ForMySql("SELECT c.\"Id\" FROM claims.claims AS c JOIN claims.payers AS p");
        Assert.Equal("SELECT c.`Id` FROM claims AS c JOIN payers AS p", sql);
    }
}

/// <summary>Runs on whichever database TEST_DB points at: Postgres by default, SQL Server or MySQL in the other CI jobs.</summary>
[Collection(ClaimsApiCollection.Name)]
public class PortableDatabaseTests(ClaimsFactory f)
{
    // MySQL has no schema inside a database.
    private static string View(string name) => ClaimsFactory.IsMySql ? name : $"claims.{name}";

    [FactIfDb]
    public async Task The_audit_hash_chain_still_verifies()
    {
        // The weekly report writes an audit row; the chain hashes each row's time in the "O" format, so this
        // fails on SQL Server or MySQL if times come back without their UTC kind or lose their microseconds.
        var c = f.CreateClient();
        c.DefaultRequestHeaders.Add("X-Report-Key", ClaimsFactory.ReportsKey);
        (await c.GetAsync("/internal/reports/weekly?format=xlsx")).EnsureSuccessStatusCode();

        using var scope = f.Services.CreateScope();
        var (ok, count, brokenAt) = await AuditChain.VerifyAsync(scope.ServiceProvider.GetRequiredService<ClaimsDb>());
        Assert.True(ok, $"Audit chain broken at row {brokenAt}");
        Assert.True(count > 0);
    }

    [FactIfDb]
    public async Task The_claims_view_has_one_row_per_claim_and_no_patient_columns()
    {
        await f.AddPaidClaimAsync();                       // also starts the host, which migrates and seeds
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClaimsDb>();

        // COUNT(*) is a bigint on MySQL and an int on SQL Server, so each reads its own type.
        long inView = ClaimsFactory.IsMySql
            ? await db.Database.SqlQueryRaw<long>("SELECT COUNT(*) AS Value FROM rpt_claims").SingleAsync()
            : await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM claims.rpt_claims").SingleAsync();
        Assert.Equal(await db.Claims.LongCountAsync(), inView);

        var columns = await ColumnsAsync(db, "rpt_claims");
        Assert.Contains("claim_number", columns);
        Assert.Contains("billed_amount", columns);
        Assert.DoesNotContain(columns, c => c.Contains("patient") && c != "patient_paid_amount" || c.Contains("name") && c != "payer_name"
                                            || c.Contains("member") || c.Contains("birth"));
    }

    [FactIfDb]
    public async Task Every_reporting_view_can_be_read()
    {
        await f.AddPaidClaimAsync();
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClaimsDb>();
        foreach (var view in ReportViewSql.ViewNames)
            Assert.NotEmpty(await ColumnsAsync(db, view));
    }

    [FactIfDb]
    public async Task Two_saves_of_the_same_claim_the_second_gets_a_conflict()
    {
        var id = await f.AddPaidClaimAsync();
        using var s1 = f.Services.CreateScope();
        using var s2 = f.Services.CreateScope();
        var db1 = s1.ServiceProvider.GetRequiredService<ClaimsDb>();
        var db2 = s2.ServiceProvider.GetRequiredService<ClaimsDb>();
        var first = await db1.Claims.SingleAsync(c => c.Id == id);
        var second = await db2.Claims.SingleAsync(c => c.Id == id);   // both loaded before either saves

        first.DenialReason = "first";
        await db1.SaveChangesAsync();

        second.DenialReason = "second";
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db2.SaveChangesAsync());
    }

    private static async Task<List<string>> ColumnsAsync(ClaimsDb db, string view)
    {
        DbConnection conn = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync();
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT * FROM {View(view)} WHERE 1 = 0";
            await using var reader = await cmd.ExecuteReaderAsync();
            return Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToList();
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}
