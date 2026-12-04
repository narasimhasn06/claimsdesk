using System.Security.Cryptography;
using ClaimsDesk.Shared.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Gateway.Data;

public static class IdentitySeeder
{
    public const string BreakGlassEmail = "breakglass@summitbilling.test";

    public static async Task RunAsync(IServiceProvider services, IConfiguration config)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IdentityDb>().Database.MigrateAsync();

        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in Roles.All)
            if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole(role));

        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        if (await users.FindByEmailAsync(BreakGlassEmail) is null)
        {
            var bg = new AppUser { UserName = BreakGlassEmail, Email = BreakGlassEmail, EmailConfirmed = true, DisplayName = "Emergency Access" };
            var unknownPassword = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)) + "aA1!";
            Check(await users.CreateAsync(bg, unknownPassword));
            await users.AddToRoleAsync(bg, Roles.Admin);
            await users.SetLockoutEndDateAsync(bg, DateTimeOffset.UtcNow.AddYears(100));
        }

        var demoPassword = config["Seed:DemoViewerPassword"];
        if (!string.IsNullOrWhiteSpace(demoPassword))
        {
            const string demoEmail = "demo@summitbilling.test";
            var demoUser = await users.FindByEmailAsync(demoEmail);
            if (demoUser is null)
            {
                demoUser = new AppUser { UserName = demoEmail, Email = demoEmail, EmailConfirmed = true, DisplayName = "Demo Visitor" };
                Check(await users.CreateAsync(demoUser, demoPassword));
                await users.AddToRoleAsync(demoUser, Roles.Viewer);
            }
            await users.SetLockoutEnabledAsync(demoUser, false);   // a public login must not be lockable by strangers
        }

        var password = config["Seed:DefaultPassword"];
        if (string.IsNullOrWhiteSpace(password)) return;   // no demo users without a configured password

        (string Email, string Name, string Role)[] demo =
        [
            ("admin@summitbilling.test",  "Ava Admin",   Roles.Admin),
            ("biller@summitbilling.test", "Ben Biller",  Roles.Biller),
            ("viewer@summitbilling.test", "Vera Viewer", Roles.Viewer)
        ];
        foreach (var (email, name, role) in demo)
        {
            if (await users.FindByEmailAsync(email) is not null) continue;
            var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true, DisplayName = name };
            Check(await users.CreateAsync(user, password));
            await users.AddToRoleAsync(user, role);
        }
    }

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
    }
}