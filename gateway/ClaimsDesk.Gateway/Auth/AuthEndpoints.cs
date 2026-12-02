using System.Security.Claims;
using ClaimsDesk.Gateway.Data;
using Microsoft.AspNetCore.Identity;

namespace ClaimsDesk.Gateway.Auth;

public sealed record LoginRequest(string Email, string Password);

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        var auth = app.MapGroup("/api/auth");

        auth.MapPost("/login", async (LoginRequest req, UserManager<AppUser> users,
            SignInManager<AppUser> signIn, TokenService tokens, HttpResponse res) =>
        {
            var user = await users.FindByEmailAsync(req.Email ?? "");
            if (user is null) return Fail();
            var result = await signIn.CheckPasswordSignInAsync(user, req.Password ?? "", lockoutOnFailure: true);
            if (!result.Succeeded) return Fail();
            var t = await tokens.IssueAsync(user);
            TokenService.SetCookie(res, t.RefreshToken, t.RefreshExpiresAt);
            return Results.Ok(new { t.AccessToken, t.ExpiresIn, t.User });
        }).AllowAnonymous().RequireRateLimiting("login");

        auth.MapPost("/refresh", async (HttpRequest req, HttpResponse res, UserManager<AppUser> users, TokenService tokens) =>
        {
            if (!req.Cookies.TryGetValue(TokenService.RefreshCookie, out var raw)) return Results.Unauthorized();
            var stored = await tokens.FindAsync(raw);
            if (stored is null || stored.ExpiresAt <= DateTime.UtcNow) return Results.Unauthorized();
            if (stored.RevokedAt is not null)            // an old token came back: treat it as stolen
            {
                await tokens.RevokeAllAsync(stored.UserId);
                return Results.Unauthorized();
            }
            var user = await users.FindByIdAsync(stored.UserId);
            if (user is null || await users.IsLockedOutAsync(user)) return Results.Unauthorized();

            stored.RevokedAt = DateTime.UtcNow;           // rotate: saved together with the new token
            var t = await tokens.IssueAsync(user, stored.ExpiresAt);
            TokenService.SetCookie(res, t.RefreshToken, t.RefreshExpiresAt);
            return Results.Ok(new { t.AccessToken, t.ExpiresIn, t.User });
        }).AllowAnonymous();

        auth.MapPost("/logout", async (HttpRequest req, HttpResponse res, TokenService tokens) =>
        {
            if (req.Cookies.TryGetValue(TokenService.RefreshCookie, out var raw) &&
                await tokens.FindAsync(raw) is { } stored)
                await tokens.RevokeAllAsync(stored.UserId);   // signs this user out on every device
            TokenService.ClearCookie(res);
            return Results.NoContent();
        }).AllowAnonymous();

        auth.MapGet("/me", (ClaimsPrincipal u) => Results.Ok(new
        {
            id = u.FindFirstValue("sub"), email = u.FindFirstValue("email"), name = u.FindFirstValue("name"),
            roles = u.FindAll("role").Select(c => c.Value)
        }));
    }

    private static IResult Fail() =>
        Results.Problem("Invalid email or password, or the account is locked.", statusCode: StatusCodes.Status401Unauthorized);
}