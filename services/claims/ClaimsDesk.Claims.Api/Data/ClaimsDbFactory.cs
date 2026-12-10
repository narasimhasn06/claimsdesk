using ClaimsDesk.Shared.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ClaimsDesk.Claims.Api.Data;

/// <summary>
/// Used only by "dotnet ef" to build Postgres migrations for <see cref="ClaimsDb"/>. It never connects.
/// Without it, "dotnet ef ... --context ClaimsDb" can end up with a SqlServerClaimsDb (a ClaimsDb too) and write a
/// SQL Server migration instead. Keep the options in step with Program.cs.
/// </summary>
public sealed class ClaimsDbFactory : IDesignTimeDbContextFactory<ClaimsDb>
{
    public ClaimsDb CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ClaimsDb>()
            .UseNpgsql("Host=localhost;Database=claimsdesk_design",
                npg => npg.MigrationsHistoryTable("__EFMigrationsHistory", "claims"))
            .Options;
        return new ClaimsDb(options, FieldCipher.Create(new byte[32], new byte[32]));
    }
}
