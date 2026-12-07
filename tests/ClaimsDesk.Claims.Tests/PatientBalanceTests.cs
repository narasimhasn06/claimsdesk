using ClaimsDesk.Claims.Api.Domain;

namespace ClaimsDesk.Claims.Tests;

public class PatientBalanceTests
{
    private static InsuranceClaim Claim(ClaimStatus s, decimal? allowed, decimal? paid) =>
        new() { Status = s, AllowedAmount = allowed, PaidAmount = paid };

    [Fact] public void Allowed_minus_paid() => Assert.Equal(45m, ClaimRules.PatientBalance(Claim(ClaimStatus.PartiallyPaid, 120m, 75m)));
    [Fact] public void Fully_paid_owes_nothing() => Assert.Equal(0m, ClaimRules.PatientBalance(Claim(ClaimStatus.Paid, 120m, 120m)));
    [Fact] public void Overpaid_never_goes_negative() => Assert.Equal(0m, ClaimRules.PatientBalance(Claim(ClaimStatus.Paid, 100m, 130m)));
    [Fact] public void Denied_has_no_balance() => Assert.Null(ClaimRules.PatientBalance(Claim(ClaimStatus.Denied, null, null)));
    [Fact] public void Unknown_allowed_amount_has_no_balance() => Assert.Null(ClaimRules.PatientBalance(Claim(ClaimStatus.Paid, null, 50m)));
}