using System.Security.Claims;
using ClaimsDesk.Payments.Api.Razorpay;
using ClaimsDesk.Shared.Audit;
using ClaimsDesk.Shared.Auth;
using Microsoft.Extensions.Options;

namespace ClaimsDesk.Payments.Api.Endpoints;

public sealed record CreateLinkRequest(int ClaimId);

public static class PaymentsEndpoints
{
    private const int MaxWebhookBytes = 256 * 1024;

    public static void MapPaymentsEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/payments");
        g.MapPost("/links", CreateLink).RequireAuthorization(Policies.Edit);              // Admin, Biller
        g.MapGet("/claims/{claimId:int}", ListForClaim).RequireAuthorization(Policies.Edit);
        g.MapGet("/claims/{claimId:int}/receipts", ReceiptsForClaim).RequireAuthorization(Policies.Edit);
        g.MapGet("/reconciliation", CheckLedgers).RequireAuthorization(Policies.Edit);
        g.MapPost("/webhook", Webhook).AllowAnonymous();                                  // Razorpay; the signature is the guard

        var pub = g.MapGroup("/public").AllowAnonymous();                                 // the patient, not signed in
        pub.MapGet("/status", PublicStatus);                                              // guard: an unguessable reference id
        pub.MapGet("/receipt/{paymentId:guid}", PublicReceipt);                           // guard: the receipt signature
    }

    private static async Task<IResult> CreateLink(CreateLinkRequest req, PaymentService svc,
        ClaimsPrincipal user, IAuditLog audit, CancellationToken ct)
    {
        if (req.ClaimId <= 0) return Results.Problem("A claim id is required.", statusCode: StatusCodes.Status400BadRequest);
        var result = await svc.CreateLinkAsync(req.ClaimId, user.FindFirstValue("email"), ct);
        if (!result.Ok)
        {
            var status = result.Error switch
            {
                "claim-not-found" => StatusCodes.Status404NotFound,
                "no-balance" or "below-minimum" => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status502BadGateway
            };
            return Results.Problem(Message(result.Error), statusCode: status);
        }

        var l = result.Link!;
        if (!result.Reused)
            await audit.WriteAsync("PaymentLink", "Claim", req.ClaimId.ToString(), $"link {l.Amount:0.00} {l.Currency}");
        return Results.Ok(new { linkId = l.Id, shortUrl = l.ShortUrl, amount = l.Amount, currency = l.Currency, reused = result.Reused });
    }

    private static async Task<IResult> ListForClaim(int claimId, PaymentService svc, CancellationToken ct) =>
        Results.Ok(await svc.ListForClaimAsync(claimId, ct));

    private static async Task<IResult> ReceiptsForClaim(int claimId, PaymentService svc, CancellationToken ct) =>
        Results.Ok(await svc.ReceiptsForClaimAsync(claimId, ct));

    private static async Task<IResult> CheckLedgers(PaymentService svc, IAuditLog audit, CancellationToken ct)
    {
        try
        {
            var check = await svc.CheckLedgersAsync(ct);
            await audit.WriteAsync("View", "Report", "ledger-check", $"{check.Differences.Count} differences");
            return Results.Ok(check);
        }
        catch (HttpRequestException)
        {
            return Results.Problem("The Claims service could not be reached.", statusCode: StatusCodes.Status502BadGateway);
        }
    }

    private static async Task<IResult> PublicStatus(string? reference, PaymentService svc, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reference) || reference.Length > 40) return Results.NotFound();
        var status = await svc.StatusByReferenceAsync(reference, ct);
        return status is null ? Results.NotFound() : Results.Ok(status);
    }

    private static async Task<IResult> PublicReceipt(Guid paymentId, string? sig, PaymentService svc, CancellationToken ct)
    {
        var receipt = await svc.GetReceiptAsync(paymentId, sig, ct);
        return receipt is null ? Results.NotFound() : Results.Ok(receipt);
    }

    private static async Task<IResult> Webhook(HttpRequest req, PaymentService svc,
        IOptions<RazorpayOptions> options, ILogger<PaymentService> log, CancellationToken ct)
    {
        if (req.ContentLength is > MaxWebhookBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        using var ms = new MemoryStream();
        await req.Body.CopyToAsync(ms, ct);
        var body = ms.ToArray();                                  // the raw bytes, exactly as received
        if (body.Length > MaxWebhookBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

        if (!WebhookVerifier.IsValid(body, req.Headers["X-Razorpay-Signature"].ToString(), options.Value.WebhookSecret))
        {
            log.LogWarning("Payment webhook refused: bad signature");      // never log the body
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var eventId = req.Headers["X-Razorpay-Event-Id"].ToString();
        var ev = WebhookVerifier.Parse(body);
        if (string.IsNullOrWhiteSpace(eventId) || eventId.Length > 100 || ev is null) return Results.BadRequest();

        var outcome = await svc.HandleWebhookAsync(eventId, ev, ct);      // an exception here means 500, so Razorpay retries
        return Results.Ok(new { outcome = outcome.ToString() });
    }

    private static string Message(string? error) => error switch
    {
        "claim-not-found" => "Claim not found.",
        "no-balance" => "This claim has no patient balance.",
        "below-minimum" => "The balance is below the smallest payment the provider accepts (1.00).",
        "not-configured" => "Payments are not configured on this server.",
        "currency-not-supported" => "The payment currency setting is not supported.",
        _ => $"The payment provider refused the request ({error})."
    };
}