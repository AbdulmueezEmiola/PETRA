using Petra.Domain.Exceptions;
using Petra.Domain.Exceptions.Rules;
using Petra.Domain.Payments;
using Xunit;

namespace Petra.UnitTests.Domain.Rules;

public sealed class ValueDateRuleTests
{
    // A fixed "now" so the tests are deterministic.
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 6);

    [Fact]
    public void Today_passes()
    {
        var payment = NewPayment(Today);
        var outcome = new ValueDateRule().Evaluate(payment, Context());

        Assert.Null(outcome);
    }

    [Fact]
    public void Exactly_30_days_ahead_passes()
    {
        var payment = NewPayment(Today.AddDays(30));
        var outcome = new ValueDateRule().Evaluate(payment, Context());

        Assert.Null(outcome);
    }

    [Fact]
    public void Tomorrow_passes()
    {
        var payment = NewPayment(Today.AddDays(1));
        var outcome = new ValueDateRule().Evaluate(payment, Context());

        Assert.Null(outcome);
    }

    [Fact]
    public void Yesterday_fails_with_medium_severity()
    {
        var payment = NewPayment(Today.AddDays(-1));
        var outcome = new ValueDateRule().Evaluate(payment, Context());

        Assert.NotNull(outcome);
        Assert.Equal(RuleCode.ValueDate, outcome!.RuleCode);
        Assert.Equal(Severity.Medium, outcome.Severity);
    }

    [Fact]
    public void Far_past_fails()
    {
        var payment = NewPayment(Today.AddYears(-1));
        var outcome = new ValueDateRule().Evaluate(payment, Context());

        Assert.NotNull(outcome);
        Assert.Equal(RuleCode.ValueDate, outcome!.RuleCode);
    }

    [Fact]
    public void Exactly_31_days_ahead_fails()
    {
        var payment = NewPayment(Today.AddDays(31));
        var outcome = new ValueDateRule().Evaluate(payment, Context());

        Assert.NotNull(outcome);
        Assert.Equal(RuleCode.ValueDate, outcome!.RuleCode);
        Assert.Equal(Severity.Medium, outcome.Severity);
    }

    [Fact]
    public void Far_future_fails()
    {
        var payment = NewPayment(Today.AddYears(1));
        var outcome = new ValueDateRule().Evaluate(payment, Context());

        Assert.NotNull(outcome);
        Assert.Equal(RuleCode.ValueDate, outcome!.RuleCode);
    }

    private static RuleContext Context() => new()
    {
        Now = FixedNow,
        PriorPayments = Array.Empty<Payment>(),
        AllowedCurrencies = new[] { "EUR" },
        AmountLimit = decimal.MaxValue,
        ExpectedPayments = Array.Empty<ExpectedPayment>(),
    };

    private static Payment NewPayment(DateOnly valueDate) => new()
    {
        PaymentId = Guid.NewGuid(),
        EndToEndId = "INV-1",
        DebtorIban = "GB82WEST12345698765432",
        CreditorIban = "DE89370400440532013000",
        Amount = 100m,
        Currency = "EUR",
        ValueDate = valueDate,
    };
}