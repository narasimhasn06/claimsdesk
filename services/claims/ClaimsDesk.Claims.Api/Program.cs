using System.Text.Json.Serialization;
using ClaimsDesk.Claims.Api.Contracts;
using ClaimsDesk.Claims.Api.Data;
using ClaimsDesk.Claims.Api.Endpoints;
using ClaimsDesk.Shared.Audit;
using ClaimsDesk.Shared.Auth;
using ClaimsDesk.Shared.Errors;
using ClaimsDesk.Shared.Logging;
using ClaimsDesk.Shared.Security;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Serilog;
using ClaimsDesk.Claims.Api.Notifications;

var builder = WebApplication.CreateBuilder(args);
builder.AddClaimsDeskLogging<ClaimsDb>("claims");
builder.Services.AddHttpClient<DenialNotifier>();
builder.Services.AddHttpClient<ClaimEventNotifier>();
builder.Services.AddSingleton<FieldCipher>();
builder.Services.AddDbContext<ClaimsDb>(o => o
    .UseNpgsql(builder.Configuration.GetConnectionString("Claims"),
        npg => npg.MigrationsHistoryTable("__EFMigrationsHistory", "claims"))
    .UseAsyncSeeding((ctx, _, ct) => ClaimsSeed.RunAsync((ClaimsDb)ctx, ct)));
builder.Services.AddClaimsDeskJwt(builder.Configuration);
builder.Services.AddClaimsDeskErrors();
builder.Services.AddClaimsDeskAudit<ClaimsDb>();
builder.Services.AddScoped<IValidator<CreateClaimRequest>, CreateClaimValidator>();
builder.Services.AddScoped<IValidator<ChangeStatusRequest>, ChangeStatusValidator>();
builder.Services.AddScoped<IValidator<ImportClaimRequest>, ImportClaimValidator>();
builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

app.UseCorrelationId();          // first, so every log line and error below carries the id
app.UseClaimsDeskErrors();
app.UseSerilogRequestLogging();
app.UseAuthentication();
app.UseAuthorization();
if (app.Environment.IsDevelopment()) app.MapOpenApi().AllowAnonymous();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapClaimsEndpoints();
app.MapInternalPaymentEndpoints();
app.MapReportsEndpoints();

using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<ClaimsDb>().Database.MigrateAsync();   // also runs the seed

app.Run();

public partial class Program;     // lets the tests start the service