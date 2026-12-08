using Petra.Domain.Exceptions;
using Petra.Domain.Exceptions.Rules;
using Petra.Domain.Payments;
using Xunit;

namespace Petra.UnitTests.Domain.Rules;

public sealed class ReconMismatchRuleTests
{
    [Fact]
    public void Matching_expected_payment_passes()
    {
        var payment = NewPayment("INV-1", 100m);
        var outcome = new ReconMismatchRule().Evaluate(payment, Context(
            new ExpectedPayment("INV-1", 100m, "EUR")));
        Assert.Null(outcome);
    }

    [Fact]
    public void No_expected_payment_fails_with_medium_severity()
    {
        var payment = NewPayment("INV-999", 100m);
        var outcome = new ReconMismatchRule().Evaluate(payment, Context(
            new ExpectedPayment("INV-1", 100m, "EUR")));

        Assert.NotNull(outcome);
        Assert.Equal(RuleCode.ReconMismatch, outcome!.RuleCode);
        Assert.Equal(Severity.Medium, outcome.Severity);
    }

    [Fact]
    public void Amount_mismatch_fails()
    {
        var payment = NewPayment("INV-1", 100m);
        var outcome = new ReconMismatchRule().Evaluate(payment, Context(
            new ExpectedPayment("INV-1", 99.99m, "EUR")));

        Assert.NotNull(outcome);
        Assert.Equal(RuleCode.ReconMismatch, outcome!.RuleCode);
    }

    [Fact]
    public void Empty_expected_list_fails()
    {
        var payment = NewPayment("INV-1", 100m);
        var outcome = new ReconMismatchRule().Evaluate(payment, Context());

        Assert.NotNull(outcome);
        Assert.Equal(RuleCode.ReconMismatch, outcome!.RuleCode);
    }

    private static RuleContext Context(params ExpectedPayment[] expected) => new()
    {
        Now = DateTimeOffset.UtcNow,
        PriorPayments = Array.Empty<Payment>(),
        AllowedCurrencies = new[] { "EUR" },
        AmountLimit = decimal.MaxValue,
        ExpectedPayments = expected,
    };

    private static Payment NewPayment(string endToEndId, decimal amount) => new()
    {
        PaymentId = Guid.NewGuid(),
        EndToEndId = endToEndId,
        DebtorIban = "GB82WEST12345698765432",
        CreditorIban = "DE89370400440532013000",
        Amount = amount,
        Currency = "EUR",
        ValueDate = new DateOnly(2027, 1, 15),
    };
}