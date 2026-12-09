using ClaimsDesk.Payments.Api.Razorpay;
using Xunit;

public class ReceiptTests
{
    private const string Key = "test-webhook-secret";

    [Fact]
    public void The_receipt_number_comes_from_the_payment_id() =>
        Assert.Equal("R-ABC123XYZ", Receipts.Number("pay_abc123xyz"));

    [Fact]
    public void A_signature_made_here_verifies()
    {
        var id = Guid.NewGuid();
        Assert.True(Receipts.Verify(id, Receipts.Sign(id, Key), Key));
    }

    [Fact]
    public void A_wrong_signature_another_payment_or_another_key_is_refused()
    {
        var id = Guid.NewGuid();
        var sig = Receipts.Sign(id, Key);
        Assert.False(Receipts.Verify(id, "0000", Key));
        Assert.False(Receipts.Verify(id, null, Key));
        Assert.False(Receipts.Verify(Guid.NewGuid(), sig, Key));
        Assert.False(Receipts.Verify(id, sig, "another-key"));
    }

    [Fact]
    public void Without_a_key_there_are_no_receipt_links()
    {
        var id = Guid.NewGuid();
        Assert.Equal("", Receipts.Sign(id, ""));
        Assert.False(Receipts.Verify(id, "", ""));
    }
}

public class LedgerRulesTests
{
    private static LedgerEntry E(string id, int claim, decimal amount) => new(id, claim, amount);

    [Fact]
    public void Identical_ledgers_have_no_differences()
    {
        var r = LedgerRules.Compare([E("pay_1", 1, 10m), E("pay_2", 2, 5m)], [E("pay_2", 2, 5m), E("pay_1", 1, 10m)]);
        Assert.Empty(r.Differences);
        Assert.Equal(15m, r.PaymentsTotal);
        Assert.Equal(15m, r.ClaimsTotal);
    }

    [Fact]
    public void A_payment_the_claim_never_received_is_missing_in_claims()
    {
        var r = LedgerRules.Compare([E("pay_1", 1, 10m)], []);
        var d = Assert.Single(r.Differences);
        Assert.Equal("missing-in-claims", d.Problem);
        Assert.Equal(10m, d.PaymentsAmount);
        Assert.Null(d.ClaimsAmount);
    }

    [Fact]
    public void A_payment_only_the_claim_has_is_missing_in_payments()
    {
        var r = LedgerRules.Compare([], [E("pay_1", 1, 10m)]);
        var d = Assert.Single(r.Differences);
        Assert.Equal("missing-in-payments", d.Problem);
        Assert.Null(d.PaymentsAmount);
        Assert.Equal(10m, d.ClaimsAmount);
    }

    [Fact]
    public void Another_amount_or_another_claim_is_a_difference()
    {
        Assert.Equal("different", Assert.Single(LedgerRules.Compare([E("pay_1", 1, 10m)], [E("pay_1", 1, 9m)]).Differences).Problem);
        Assert.Equal("different", Assert.Single(LedgerRules.Compare([E("pay_1", 1, 10m)], [E("pay_1", 2, 10m)]).Differences).Problem);
    }
}
