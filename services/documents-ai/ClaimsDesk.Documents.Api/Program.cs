using ClaimsDesk.Documents.Api.Data;
using ClaimsDesk.Shared.Auth;
using ClaimsDesk.Shared.Errors;
using ClaimsDesk.Shared.Logging;
using Microsoft.EntityFrameworkCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.AddClaimsDeskLogging<DocumentsDb>("documents");

builder.Services.AddDbContext<DocumentsDb>(o => o.UseNpgsql(
    builder.Configuration.GetConnectionString("Documents"),
    npg => npg.MigrationsHistoryTable("__EFMigrationsHistory", "documents")));
builder.Services.AddClaimsDeskJwt(builder.Configuration);
builder.Services.AddClaimsDeskErrors();
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseCorrelationId();
app.UseClaimsDeskErrors();
app.UseSerilogRequestLogging();
app.UseAuthentication();
app.UseAuthorization();
if (app.Environment.IsDevelopment()) app.MapOpenApi().AllowAnonymous();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapGet("/api/documents", async (DocumentsDb db) =>
    await db.Documents.AsNoTracking().OrderByDescending(d => d.UploadedAt).Take(50)
        .Select(d => new { d.Id, d.OriginalFileName, d.Status, d.UploadedAt }).ToListAsync())
    .RequireAuthorization(Policies.Read);

using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<DocumentsDb>().Database.MigrateAsync();

app.Run();