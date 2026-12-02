using ClaimsDesk.Shared.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ClaimsDesk.Gateway.Data;

public static class IdentitySeeder
{
    public static async Task RunAsync(IServiceProvider services, IConfiguration config)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IdentityDb>().Database.MigrateAsync();

        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in Roles.All)
            if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole(role));

        var password = config["Seed:DefaultPassword"];
        if (string.IsNullOrWhiteSpace(password)) return;   // no demo users without a configured password

        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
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
            var result = await users.CreateAsync(user, password);
            if (!result.Succeeded)
                throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
            await users.AddToRoleAsync(user, role);
        }
    }
}