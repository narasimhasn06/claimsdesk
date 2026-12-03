using ClaimsDesk.Documents.Api.Extraction;

namespace ClaimsDesk.Documents.Tests;

public class DocumentTextTests
{
    [Fact]
    public void Pdf_png_and_jpeg_are_recognised_by_their_first_bytes()
    {
        Assert.Equal("application/pdf", DocumentText.DetectContentType("%PDF-1.7\n"u8));
        Assert.Equal("image/png", DocumentText.DetectContentType(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0 }));
        Assert.Equal("image/jpeg", DocumentText.DetectContentType(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }));
    }

    [Theory]
    [InlineData("MZ")]            // a Windows program
    [InlineData("<html>")]
    [InlineData("not a pdf")]
    public void Other_files_are_refused_whatever_their_name(string start) =>
        Assert.Null(DocumentText.DetectContentType(System.Text.Encoding.ASCII.GetBytes(start)));
}

public class DocumentChecksTests
{
    private static readonly DateOnly Today = new(2026, 12, 3);

    private static Dictionary<string, double> AllSure() => DocumentChecks.Fields.ToDictionary(f => f, _ => 0.99);

    private static ExtractedClaim Good() => new(
        new ExtractedPatient("Maria", "Lopez", new DateOnly(1984, 3, 12), "FAKE-EV000001"),
        "Northwind Health Plan", new DateOnly(2026, 10, 6), "Paid", null,
        [new ExtractedLine("99213", ["E11.9"], 1, 145m)], 145m, 110m, 110m, false, AllSure());

    [Fact]
    public void A_clean_claim_has_no_review_reasons() =>
        Assert.Empty(DocumentChecks.Run(Good(), 0.85, Today));

    [Fact]
    public void Totals_that_dont_add_up_go_to_review() =>
        Assert.Contains(DocumentChecks.Run(Good() with { BilledAmount = 160m }, 0.85, Today), r => r.Contains("add up"));

    [Fact]
    public void A_denied_claim_showing_a_payment_goes_to_review() =>
        Assert.Contains(DocumentChecks.Run(Good() with { Status = "Denied", DenialReason = "CO-50", AllowedAmount = 0m, PaidAmount = 10m }, 0.85, Today),
            r => r.Contains("Denied"));

    [Fact]
    public void Hidden_instructions_go_to_review() =>
        Assert.Contains(DocumentChecks.Run(Good() with { SuspiciousInstructions = true }, 0.85, Today), r => r.Contains("instruct"));

    [Fact]
    public void A_bad_icd_code_goes_to_review() =>
        Assert.Contains(DocumentChecks.Run(Good() with { Lines = [new ExtractedLine("99213", ["E119"], 1, 145m)] }, 0.85, Today),
            r => r.Contains("ICD"));

    [Fact]
    public void Low_confidence_goes_to_review()
    {
        var confidence = AllSure();
        confidence["memberId"] = 0.4;
        Assert.Contains(DocumentChecks.Run(Good() with { Confidence = confidence }, 0.85, Today), r => r.Contains("memberId"));
    }

    [Fact]
    public void Without_a_threshold_confidence_is_ignored() =>
        Assert.Empty(DocumentChecks.Run(Good() with { Confidence = null }, null, Today));
}