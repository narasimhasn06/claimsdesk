namespace ClaimsDesk.Documents.Api.Extraction;

public sealed record ExtractedPatient(string? FirstName, string? LastName, DateOnly? DateOfBirth, string? MemberId);
public sealed record ExtractedLine(string? CptCode, string[]? IcdCodes, int? Units, decimal? ChargeAmount);

public sealed record ExtractedClaim(
    ExtractedPatient? Patient,
    string? PayerName,
    DateOnly? DateOfService,
    string? Status,                       // Paid, PartiallyPaid or Denied
    string? DenialReason,
    List<ExtractedLine>? Lines,
    decimal? BilledAmount,
    decimal? AllowedAmount,
    decimal? PaidAmount,
    bool SuspiciousInstructions,
    Dictionary<string, double>? Confidence);

public sealed record ExtractionResult(ExtractedClaim? Claim, string? Error, string Model,
    long InputTokens, long OutputTokens, int Milliseconds);