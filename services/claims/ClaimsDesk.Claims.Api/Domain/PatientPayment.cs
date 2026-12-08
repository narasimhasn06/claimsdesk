namespace ClaimsDesk.Claims.Api.Domain;

// One row per payment the patient made. The unique PaymentId is what makes a replay harmless.
public sealed class PatientPayment
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public int ClaimId { get; set; }
    public string PaymentId { get; set; } = "";
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    public DateTime PaidAt { get; set; }
}