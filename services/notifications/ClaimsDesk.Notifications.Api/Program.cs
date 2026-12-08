using ClaimsDesk.Notifications.Api.Alerts;
using ClaimsDesk.Notifications.Api.Data;
using ClaimsDesk.Notifications.Api.Endpoints;
using ClaimsDesk.Shared.Audit;
using ClaimsDesk.Shared.Auth;
using ClaimsDesk.Shared.Errors;
using ClaimsDesk.Shared.Logging;
using Microsoft.EntityFrameworkCore;
using Serilog;
using ClaimsDesk.Notifications.Api.Sms;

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
builder.Services.AddSingleton<ClaimsDesk.Shared.Security.FieldCipher>();
builder.Services.Configure<TwilioOptions>(builder.Configuration.GetSection("Twilio"));
builder.Services.Configure<MessagingOptions>(builder.Configuration.GetSection("Messaging"));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<TwilioSender>();
builder.Services.AddSingleton<IMessageChannel, TwilioSmsChannel>();
builder.Services.AddSingleton<IMessageChannel, TwilioWhatsAppChannel>();
builder.Services.AddScoped<MessageService>();
builder.Services.AddHostedService<DeferredSendWorker>();

var app = builder.Build();

app.UseCorrelationId();
app.UseClaimsDeskErrors();
app.UseSerilogRequestLogging();   // keep whatever your file has here
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapNotificationEndpoints();
app.MapSupportEndpoints();
app.MapMessagingEndpoints();

using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<NotificationsDb>().Database.MigrateAsync();

app.Run();