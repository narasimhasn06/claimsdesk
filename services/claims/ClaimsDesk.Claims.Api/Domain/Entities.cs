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
    public string FirstName { get; set; } = "";     // encrypted in the database
    public string LastName { get; set; } = "";      // encrypted
    public DateOnly DateOfBirth { get; set; }       // encrypted
    public string MemberId { get; set; } = "";      // encrypted
    public string MemberIdHash { get; set; } = "";  // HMAC of MemberId, for lookups and uniqueness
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
    public uint Version { get; set; }                // Postgres xmin: stops two people overwriting each other
    public List<ClaimLine> Lines { get; set; } = [];
    public List<ClaimStatusChange> History { get; set; } = [];
    public Guid? SourceDocumentId { get; set; }
    public decimal PatientPaidAmount { get; set; }
}

public sealed class ClaimLine
{
    public int Id { get; set; }
    public int ClaimId { get; set; }
    public int LineNumber { get; set; }
    public string CptCode { get; set; } = "";
    public string IcdCodes { get; set; } = "";      // comma-separated, e.g. "E11.9,I10"
    public int Units { get; set; }
    public decimal ChargeAmount { get; set; }        // per unit
}

public sealed class ClaimStatusChange
{
    public int Id { get; set; }
    public int ClaimId { get; set; }
    public ClaimStatus? FromStatus { get; set; }
    public ClaimStatus ToStatus { get; set; }
    public string ChangedBy { get; set; } = "";
    public DateTime ChangedAt { get; set; }
    public string? Note { get; set; }
}