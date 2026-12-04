using System.Security.Cryptography;
using System.Text;
using ClaimsDesk.Documents.Api.Intake;

namespace ClaimsDesk.Documents.Api.Endpoints;

public static class IntakeEndpoints
{
    private static readonly string[] Sources = ["email", "folder"];

    // Not routed by the gateway and not published by Docker: only n8n, inside the Compose network, can reach it.
    public static void MapIntakeEndpoints(this WebApplication app) =>
        app.MapPost("/intake/documents", Receive).AllowAnonymous().DisableAntiforgery();   // the key below is the lock

    private static async Task<IResult> Receive(HttpRequest request, IFormFile? file, string? source, DocumentIntake intake,
        IConfiguration config, CancellationToken ct)
    {
        var expected = config["Intake:Key"] ?? "";
        if (Encoding.UTF8.GetByteCount(expected) < 32)
            return Results.Problem("Document intake isn't configured.", statusCode: StatusCodes.Status503ServiceUnavailable);
        var given = request.Headers["X-Intake-Key"].ToString();
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(expected)))
            return Results.Problem("Wrong or missing intake key.", statusCode: StatusCodes.Status401Unauthorized);
        if (source is null || !Sources.Contains(source))
            return Results.Problem("Say where the document came from: ?source=email or ?source=folder.", statusCode: StatusCodes.Status400BadRequest);

        return await intake.IngestFileAsync(file, source, $"intake:{source}", IntakeIdentity.Id, IntakeIdentity.Email, ct);
    }
}