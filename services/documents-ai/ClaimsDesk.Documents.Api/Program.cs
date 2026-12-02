using ClaimsDesk.Documents.Api.Data;
using ClaimsDesk.Shared.Auth;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<DocumentsDb>(o => o.UseNpgsql(
    builder.Configuration.GetConnectionString("Documents"),
    npg => npg.MigrationsHistoryTable("__EFMigrationsHistory", "documents")));
builder.Services.AddClaimsDeskJwt(builder.Configuration);
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
if (app.Environment.IsDevelopment()) app.MapOpenApi().AllowAnonymous();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapGet("/api/documents", async (DocumentsDb db) =>
    await db.Documents.AsNoTracking().OrderByDescending(d => d.UploadedAt).Take(50)
        .Select(d => new { d.Id, d.OriginalFileName, d.Status, d.UploadedAt }).ToListAsync());

using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<DocumentsDb>().Database.MigrateAsync();

app.Run();