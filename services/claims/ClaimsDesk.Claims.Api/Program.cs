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
// Postgres (the default, and production), SQL Server or MySQL. Same model, same seed, each with its own migrations.
var claimsDb = builder.Configuration.GetConnectionString("Claims");
var provider = builder.Configuration["Database:Provider"] ?? "Postgres";
if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddDbContext<ClaimsDb, SqlServerClaimsDb>(o => o
        .UseSqlServer(claimsDb, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "claims"))
        .UseAsyncSeeding((ctx, _, ct) => ClaimsSeed.RunAsync((ClaimsDb)ctx, ct)));
else if (provider.Equals("MySql", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddDbContext<ClaimsDb, MySqlClaimsDb>(o => o
        .UseMySQL(claimsDb ?? throw new InvalidOperationException("ConnectionStrings:Claims is missing."),
            my => my.MigrationsHistoryTable("__EFMigrationsHistory"))   // no schema: MySQL has none inside a database
        .UseAsyncSeeding((ctx, _, ct) => ClaimsSeed.RunAsync((ClaimsDb)ctx, ct)));
else if (provider.Equals("Postgres", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddDbContext<ClaimsDb>(o => o
        .UseNpgsql(claimsDb, npg => npg.MigrationsHistoryTable("__EFMigrationsHistory", "claims"))
        .UseAsyncSeeding((ctx, _, ct) => ClaimsSeed.RunAsync((ClaimsDb)ctx, ct)));
else
    throw new InvalidOperationException($"Database:Provider must be 'Postgres', 'SqlServer' or 'MySql', not '{provider}'.");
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