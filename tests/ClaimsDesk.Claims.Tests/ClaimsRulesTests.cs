using System.Security.Cryptography;
using ClaimsDesk.Claims.Api.Contracts;
using ClaimsDesk.Claims.Api.Domain;
using ClaimsDesk.Shared.Security;

namespace ClaimsDesk.Claims.Tests;

public class FieldCipherTests
{
    private static FieldCipher NewCipher() =>
        FieldCipher.Create(RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(32));

    [Fact]
    public void Encrypt_then_decrypt_returns_the_original()
    {
        var c = NewCipher();
        var stored = c.Encrypt("Jane");
        Assert.StartsWith("v1:", stored);
        Assert.DoesNotContain("Jane", stored);
        Assert.Equal("Jane", c.Decrypt(stored));
    }

    [Fact]
    public void The_same_value_encrypts_differently_each_time()
    {
        var c = NewCipher();
        Assert.NotEqual(c.Encrypt("Jane"), c.Encrypt("Jane"));
    }

    [Fact]
    public void Hash_is_stable_and_ignores_case_and_spaces()
    {
        var c = NewCipher();
        Assert.Equal(c.Hash("fake-123"), c.Hash(" FAKE-123 "));
    }

    [Fact]
    public void A_tampered_value_is_rejected()
    {
        var c = NewCipher();
        var bytes = Convert.FromBase64String(c.Encrypt("Jane")[3..]);
        bytes[^1] ^= 1;
        Assert.ThrowsAny<CryptographicException>(() => c.Decrypt("v1:" + Convert.ToBase64String(bytes)));
    }
}

public class ClaimRulesTests
{
    [Theory]
    [InlineData(ClaimStatus.Submitted, ClaimStatus.InReview, true)]
    [InlineData(ClaimStatus.InReview, ClaimStatus.Paid, true)]
    [InlineData(ClaimStatus.Denied, ClaimStatus.InReview, true)]
    [InlineData(ClaimStatus.Submitted, ClaimStatus.Paid, false)]
    [InlineData(ClaimStatus.Paid, ClaimStatus.Denied, false)]
    public void Status_moves(ClaimStatus from, ClaimStatus to, bool allowed) =>
        Assert.Equal(allowed, ClaimRules.CanMove(from, to));
}

public class CreateClaimValidatorTests
{
    private readonly CreateClaimValidator _validator = new(TimeProvider.System);

    private static CreateClaimRequest Valid() =>
        new(1, new DateOnly(2026, 11, 1), [new ClaimLineInput("99213", ["E11.9"], 1, 125.00m)]);

    [Fact]
    public void A_good_claim_passes() => Assert.True(_validator.Validate(Valid()).IsValid);

    [Theory]
    [InlineData("9921")]
    [InlineData("992134")]
    [InlineData("ABCDE")]
    public void Bad_cpt_codes_fail(string cpt) =>
        Assert.False(_validator.Validate(Valid() with { Lines = [new ClaimLineInput(cpt, ["E11.9"], 1, 100m)] }).IsValid);

    [Theory]
    [InlineData("E119")]
    [InlineData("11.9")]
    [InlineData("E11.")]
    public void Bad_icd_codes_fail(string icd) =>
        Assert.False(_validator.Validate(Valid() with { Lines = [new ClaimLineInput("99213", [icd], 1, 100m)] }).IsValid);

    [Fact]
    public void A_future_date_of_service_fails() =>
        Assert.False(_validator.Validate(Valid() with { DateOfService = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3)) }).IsValid);

    [Fact]
    public void A_claim_without_lines_fails() =>
        Assert.False(_validator.Validate(Valid() with { Lines = [] }).IsValid);
}