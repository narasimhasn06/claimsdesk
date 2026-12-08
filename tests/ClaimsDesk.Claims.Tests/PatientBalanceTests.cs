using ClaimsDesk.Claims.Api.Domain;

namespace ClaimsDesk.Claims.Tests;

public class PatientBalanceTests
{
    private static InsuranceClaim Claim(ClaimStatus s, decimal? allowed, decimal? paid, decimal patientPaid = 0m) =>
        new() { Status = s, AllowedAmount = allowed, PaidAmount = paid, PatientPaidAmount = patientPaid };

    [Fact] public void Patient_payment_clears_the_balance() => Assert.Equal(0m, ClaimRules.PatientBalance(Claim(ClaimStatus.Paid, 100m, 80m, 20m)));
    [Fact] public void A_partial_patient_payment_leaves_the_rest() => Assert.Equal(15m, ClaimRules.PatientBalance(Claim(ClaimStatus.Paid, 100m, 80m, 5m)));
    [Fact] public void Overpaying_never_goes_negative() => Assert.Equal(0m, ClaimRules.PatientBalance(Claim(ClaimStatus.Paid, 100m, 80m, 30m)));
    [Fact] public void A_claim_still_in_review_has_no_balance() => Assert.Null(ClaimRules.PatientBalance(Claim(ClaimStatus.InReview, 100m, null, 10m)));

    [Fact] public void Allowed_minus_paid() => Assert.Equal(45m, ClaimRules.PatientBalance(Claim(ClaimStatus.PartiallyPaid, 120m, 75m)));
    [Fact] public void Fully_paid_owes_nothing() => Assert.Equal(0m, ClaimRules.PatientBalance(Claim(ClaimStatus.Paid, 120m, 120m)));
    [Fact] public void Overpaid_never_goes_negative() => Assert.Equal(0m, ClaimRules.PatientBalance(Claim(ClaimStatus.Paid, 100m, 130m)));
    [Fact] public void Denied_has_no_balance() => Assert.Null(ClaimRules.PatientBalance(Claim(ClaimStatus.Denied, null, null)));
    [Fact] public void Unknown_allowed_amount_has_no_balance() => Assert.Null(ClaimRules.PatientBalance(Claim(ClaimStatus.Paid, null, 50m)));
}