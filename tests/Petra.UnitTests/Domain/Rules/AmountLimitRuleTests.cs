using Petra.Domain.Exceptions;
using Petra.Domain.Exceptions.Rules;
using Petra.Domain.Payments;
using Xunit;

namespace Petra.UnitTests.Domain.Rules;

public sealed class AmountLimitRuleTests
{
    [Fact]
    public void Below_limit_passes()
    {
        var payment = NewPayment(999.99m);
        var outcome = new AmountLimitRule().Evaluate(payment, Context(limit: 1000m));
        Assert.Null(outcome);
    }

    [Fact]
    public void Exactly_at_limit_passes()
    {
        var payment = NewPayment(1000m);
        var outcome = new AmountLimitRule().Evaluate(payment, Context(limit: 1000m));
        Assert.Null(outcome);
    }

    [Fact]
    public void One_cent_over_fails_with_high_severity()
    {
        var payment = NewPayment(1000.01m);
        var outcome = new AmountLimitRule().Evaluate(payment, Context(limit: 1000m));

        Assert.NotNull(outcome);
        Assert.Equal(RuleCode.AmountLimit, outcome!.RuleCode);
        Assert.Equal(Severity.High, outcome.Severity);
    }

    [Fact]
    public void Far_over_fails()
    {
        var payment = NewPayment(1_000_000m);
        var outcome = new AmountLimitRule().Evaluate(payment, Context(limit: 1000m));

        Assert.NotNull(outcome);
        Assert.Equal(RuleCode.AmountLimit, outcome!.RuleCode);
    }

    private static RuleContext Context(decimal limit) => new()
    {
        Now = DateTimeOffset.UtcNow,
        PriorPayments = Array.Empty<Payment>(),
        AllowedCurrencies = new[] { "EUR" },
        AmountLimit = limit,
        ExpectedPayments = Array.Empty<ExpectedPayment>(),
    };

    private static Payment NewPayment(decimal amount) => new()
    {
        PaymentId = Guid.NewGuid(),
        EndToEndId = "INV-1",
        DebtorIban = "GB82WEST12345698765432",
        CreditorIban = "DE89370400440532013000",
        Amount = amount,
        Currency = "EUR",
        ValueDate = new DateOnly(2027, 1, 15),
    };
}