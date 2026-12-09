using ClaimsDesk.Documents.Api.Ai;
using ClaimsDesk.Documents.Api.Assistant;
using ClaimsDesk.Documents.Api.Clients;
using ClaimsDesk.Documents.Api.Data;
using ClaimsDesk.Documents.Api.Endpoints;
using ClaimsDesk.Documents.Api.Extraction;
using ClaimsDesk.Documents.Api.Storage;
using ClaimsDesk.Shared.Audit;
using ClaimsDesk.Shared.Auth;
using ClaimsDesk.Shared.Errors;
using ClaimsDesk.Shared.Logging;
using ClaimsDesk.Shared.Security;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Serilog;
using ClaimsDesk.Documents.Api.Intake;

var builder = WebApplication.CreateBuilder(args);
builder.AddClaimsDeskLogging<DocumentsDb>("documents");

builder.Services.AddSingleton<FieldCipher>();
builder.Services.AddDbContext<DocumentsDb>(o => o.UseNpgsql(
    builder.Configuration.GetConnectionString("Documents"),
    npg => npg.MigrationsHistoryTable("__EFMigrationsHistory", "documents")));
builder.Services.AddClaimsDeskJwt(builder.Configuration);
builder.Services.AddClaimsDeskErrors();
builder.Services.AddClaimsDeskAudit<DocumentsDb>();
builder.Services.AddClaimsDeskAi(builder.Configuration);
builder.Services.AddScoped<FileStore>();
builder.Services.AddScoped<DocumentExtractor>();
builder.Services.AddScoped<DocumentProcessor>();
builder.Services.AddScoped<DocumentIntake>();
builder.Services.AddSingleton<ServiceTokens>();
builder.Services.AddHttpContextAccessor();   // skip if it's already there
builder.Services.AddHttpClient<ClaimsClient>(c =>
    c.BaseAddress = new Uri(builder.Configuration["Services:Claims"] ?? "http://localhost:8081/"));
builder.Services.Configure<AssistantOptions>(builder.Configuration.GetSection(AssistantOptions.Section));
builder.Services.AddHttpClient<IClaimsReader, ClaimsReader>(c =>
{
    c.BaseAddress = new Uri(builder.Configuration["Services:Claims"] ?? "http://localhost:8081/");   // same setting as ClaimsClient
    c.Timeout = TimeSpan.FromSeconds(15);
});
builder.Services.AddScoped<AssistantService>();
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = DocumentText.MaxBytes + 64 * 1024);
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseCorrelationId();
app.UseClaimsDeskErrors();
app.UseSerilogRequestLogging();
app.UseAuthentication();
app.UseAuthorization();
if (app.Environment.IsDevelopment()) app.MapOpenApi().AllowAnonymous();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapDocumentEndpoints();
app.MapIntakeEndpoints();                    // next to the other Map...Endpoints() 
app.MapAssistantEndpoints();

using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<DocumentsDb>().Database.MigrateAsync();

app.Run();