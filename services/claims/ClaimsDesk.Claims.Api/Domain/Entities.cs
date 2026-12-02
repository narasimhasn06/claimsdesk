namespace ClaimsDesk.Claims.Api.Domain;

public enum ClaimStatus { Submitted, InReview, Paid, PartiallyPaid, Denied }

public sealed class Payer
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string PayerCode { get; set; } = "";
}

public sealed class Patient
{
    public int Id { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public DateOnly DateOfBirth { get; set; }
    public string MemberId { get; set; } = "";
    public int PayerId { get; set; }
    public Payer? Payer { get; set; }
}

public sealed class InsuranceClaim
{
    public int Id { get; set; }
    public string ClaimNumber { get; set; } = "";
    public int PatientId { get; set; }
    public Patient? Patient { get; set; }
    public int PayerId { get; set; }
    public Payer? Payer { get; set; }
    public DateOnly DateOfService { get; set; }
    public ClaimStatus Status { get; set; }
    public decimal BilledAmount { get; set; }
    public decimal? AllowedAmount { get; set; }
    public decimal? PaidAmount { get; set; }
    public string? DenialReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}