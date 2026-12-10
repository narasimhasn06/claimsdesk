using System.Threading.RateLimiting;
using ClaimsDesk.Gateway.Auth;
using ClaimsDesk.Gateway.Data;
using ClaimsDesk.Shared.Audit;
using ClaimsDesk.Shared.Auth;
using ClaimsDesk.Shared.Errors;
using ClaimsDesk.Shared.Logging;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.DataProtection;

var builder = WebApplication.CreateBuilder(args);
builder.AddClaimsDeskLogging<IdentityDb>("gateway");

builder.Services.AddDbContext<IdentityDb>(o => o.UseNpgsql(
    builder.Configuration.GetConnectionString("Identity"),
    npg => npg.MigrationsHistoryTable("__EFMigrationsHistory", "identity")));

builder.Services.AddDataProtection()
    .SetApplicationName("ClaimsDesk")
    .PersistKeysToDbContext<IdentityDb>();
builder.Services.AddIdentityCore<AppUser>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.Password.RequiredLength = 12;
        o.Password.RequireNonAlphanumeric = true;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.Lockout.AllowedForNewUsers = true;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<IdentityDb>()
    .AddSignInManager()
    .AddDefaultTokenProviders();          // includes the authenticator-app (TOTP) provider

builder.Services.AddClaimsDeskJwt(builder.Configuration);
builder.Services.AddClaimsDeskErrors();
builder.Services.AddClaimsDeskAudit<IdentityDb>();
builder.Services.AddScoped<TokenService>();
builder.Services.AddSingleton<MfaTokens>();
var proxyHops = builder.Configuration.GetValue<int>("Proxy:Hops");          // 0 locally, 2 on Render (Vercel + Render)
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.ForwardLimit = Math.Max(proxyHops, 1);
    o.KnownIPNetworks.Clear();      // the proxies' addresses aren't fixed; trust exactly proxyHops entries
    o.KnownProxies.Clear();
});

var corsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(corsOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

// Day 17: limits come from config so the end-to-end stack can sign in three users within a minute.
// Unset (as on Render) they stay at 5 sign-in calls and 120 requests per minute per IP.
var loginPerMinute = builder.Configuration.GetValue("RateLimits:LoginPerMinute", 5);
var requestsPerMinute = builder.Configuration.GetValue("RateLimits:RequestsPerMinute", 120);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ClientAddress.For(ctx, proxyHops > 0),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = loginPerMinute, Window = TimeSpan.FromMinutes(1) }));
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx => RateLimitPartition.GetFixedWindowLimiter(
        ClientAddress.For(ctx, proxyHops > 0),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = requestsPerMinute, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

if (proxyHops > 0) app.UseForwardedHeaders();

// Day 17: temporary check of which client address Render and Vercel pass on, so the sign-in limit can
// count per real visitor. Off unless Diagnostics__LogClientIpHeaders=true; logs sign-in calls only.
if (app.Configuration.GetValue<bool>("Diagnostics:LogClientIpHeaders"))
    app.Use(async (ctx, next) =>
    {
        if (ctx.Request.Path.StartsWithSegments("/api/auth/login"))
            app.Logger.LogInformation("Client IP check: remote={Remote} headers={Headers}",
                ctx.Connection.RemoteIpAddress?.ToString(),
                string.Join(" | ", ctx.Request.Headers
                    .Where(h => h.Key.Contains("for", StringComparison.OrdinalIgnoreCase)
                             || h.Key.Contains("ip", StringComparison.OrdinalIgnoreCase)
                             || h.Key.Contains("client", StringComparison.OrdinalIgnoreCase)
                             || h.Key.StartsWith("x-vercel", StringComparison.OrdinalIgnoreCase))
                    .Where(h => !h.Key.Contains("signature", StringComparison.OrdinalIgnoreCase)
                             && !h.Key.Contains("token", StringComparison.OrdinalIgnoreCase))
                    .Select(h => $"{h.Key}={h.Value}")));
        await next();
    });

app.UseCorrelationId();
app.UseClaimsDeskErrors();
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["X-Frame-Options"] = "DENY";
    h["Referrer-Policy"] = "no-referrer";
    h["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";   // the API serves JSON only
    h["Cache-Control"] = "no-store";                                              // no patient data in caches
    await next();
});
app.UseSerilogRequestLogging();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapAuthEndpoints();
app.MapReverseProxy();

await IdentitySeeder.RunAsync(app.Services, app.Configuration);
app.Run();

public partial class Program;