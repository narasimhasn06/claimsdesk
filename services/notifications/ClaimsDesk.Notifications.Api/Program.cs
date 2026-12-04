using ClaimsDesk.Notifications.Api.Alerts;
using ClaimsDesk.Notifications.Api.Data;
using ClaimsDesk.Notifications.Api.Endpoints;
using ClaimsDesk.Shared.Audit;
using ClaimsDesk.Shared.Auth;
using ClaimsDesk.Shared.Errors;
using ClaimsDesk.Shared.Logging;
using Microsoft.EntityFrameworkCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.AddClaimsDeskLogging<NotificationsDb>("notifications");
builder.Services.AddDbContext<NotificationsDb>(o => o.UseNpgsql(
    builder.Configuration.GetConnectionString("Notifications"),
    npg => npg.MigrationsHistoryTable("__EFMigrationsHistory", "notifications")));
builder.Services.AddClaimsDeskJwt(builder.Configuration);
builder.Services.AddClaimsDeskErrors();
builder.Services.AddClaimsDeskAudit<NotificationsDb>();
builder.Services.Configure<AlertOptions>(builder.Configuration.GetSection("Alerts"));
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection("Smtp"));
builder.Services.Configure<SupportOptions>(builder.Configuration.GetSection("Support"));
builder.Services.AddHttpClient("slack", c => c.Timeout = TimeSpan.FromSeconds(5));
builder.Services.AddScoped<MailSender>();
builder.Services.AddHostedService<AlertWorker>();

var app = builder.Build();

app.UseCorrelationId();
app.UseClaimsDeskErrors();
app.UseSerilogRequestLogging();   // keep whatever your file has here
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapNotificationEndpoints();
app.MapSupportEndpoints();

using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<NotificationsDb>().Database.MigrateAsync();

app.Run();