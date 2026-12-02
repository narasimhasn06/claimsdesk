using System.Text.Json.Serialization;
using ClaimsDesk.Claims.Api.Data;
using ClaimsDesk.Claims.Api.Endpoints;
using ClaimsDesk.Shared.Auth;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<ClaimsDb>(o => o
    .UseNpgsql(builder.Configuration.GetConnectionString("Claims"),
        npg => npg.MigrationsHistoryTable("__EFMigrationsHistory", "claims"))
    .UseAsyncSeeding((ctx, _, ct) => ClaimsSeed.RunAsync((ClaimsDb)ctx, ct)));
builder.Services.AddClaimsDeskJwt(builder.Configuration);
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
if (app.Environment.IsDevelopment()) app.MapOpenApi().AllowAnonymous();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapClaimsEndpoints();

using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<ClaimsDb>().Database.MigrateAsync();   // also runs the seed

app.Run();