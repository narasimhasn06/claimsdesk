using ClaimsDesk.Payments.Api;
using ClaimsDesk.Payments.Api.Clients;
using ClaimsDesk.Payments.Api.Data;
using ClaimsDesk.Payments.Api.Endpoints;
using ClaimsDesk.Payments.Api.Razorpay;
using ClaimsDesk.Shared.Audit;
using ClaimsDesk.Shared.Auth;
using ClaimsDesk.Shared.Errors;
using ClaimsDesk.Shared.Logging;
using Microsoft.EntityFrameworkCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.AddClaimsDeskLogging<PaymentsDb>("payments");

builder.Services.AddDbContext<PaymentsDb>(o => o.UseNpgsql(
    builder.Configuration.GetConnectionString("Payments"),
    npg => npg.MigrationsHistoryTable("__EFMigrationsHistory", "payments")));
builder.Services.AddClaimsDeskJwt(builder.Configuration);
builder.Services.AddClaimsDeskErrors();
builder.Services.AddClaimsDeskAudit<PaymentsDb>();
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.Configure<RazorpayOptions>(builder.Configuration.GetSection("Razorpay"));
builder.Services.Configure<InternalOptions>(builder.Configuration.GetSection("Internal"));
builder.Services.Configure<MessagingOptions>(builder.Configuration.GetSection("Messaging"));
builder.Services.AddHttpClient<IRazorpayLinks, RazorpayLinks>();
builder.Services.AddHttpClient<IClaimsClient, ClaimsClient>();
builder.Services.AddHttpClient<IPaymentNotifier, PaymentNotifier>();
builder.Services.AddScoped<PaymentService>();

var app = builder.Build();

app.UseCorrelationId();
app.UseClaimsDeskErrors();
app.UseSerilogRequestLogging();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapPaymentsEndpoints();

using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<PaymentsDb>().Database.MigrateAsync();

app.Run();

public partial class Program;     // lets the tests start the service