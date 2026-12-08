using Petra.Domain.Exceptions;
using Petra.Domain.Exceptions.Rules;
using Petra.Domain.Payments;
using Xunit;

namespace Petra.UnitTests.Domain.Rules;

public sealed class CurrencyRuleTests
{
    [Fact]
    public void Allowed_currency_passes()
    {
        var payment = NewPayment("EUR");
        var outcome = new CurrencyRule().Evaluate(payment, Context(new[] { "EUR", "USD" }));
        Assert.Null(outcome);
    }

    [Fact]
    public void Disallowed_currency_fails_with_medium_severity()
    {
        var payment = NewPayment("GBP");
        var outcome = new CurrencyRule().Evaluate(payment, Context(new[] { "EUR", "USD" }));

        Assert.NotNull(outcome);
        Assert.Equal(RuleCode.Currency, outcome!.RuleCode);
        Assert.Equal(Severity.Medium, outcome.Severity);
    }

    [Fact]
    public void Empty_allowed_list_rejects_everything()
    {
        var payment = NewPayment("EUR");
        var outcome = new CurrencyRule().Evaluate(payment, Context(Array.Empty<string>()));

        Assert.NotNull(outcome);
        Assert.Equal(RuleCode.Currency, outcome!.RuleCode);
    }

    [Fact]
    public void Currency_matching_is_case_sensitive()
    {
        var payment = NewPayment("EUR");
        // lowercase "eur" in the allowed list is a config error, not a valid match
        var outcome = new CurrencyRule().Evaluate(payment, Context(new[] { "eur" }));

        Assert.NotNull(outcome);
    }

    private static RuleContext Context(IReadOnlyCollection<string> allowed) => new()
    {
        Now = DateTimeOffset.UtcNow,
        PriorPayments = Array.Empty<Payment>(),
        AllowedCurrencies = allowed,
        AmountLimit = decimal.MaxValue,
        ExpectedPayments = Array.Empty<ExpectedPayment>(),
    };

    private static Payment NewPayment(string currency) => new()
    {
        PaymentId = Guid.NewGuid(),
        EndToEndId = "INV-1",
        DebtorIban = "GB82WEST12345698765432",
        CreditorIban = "DE89370400440532013000",
        Amount = 100m,
        Currency = currency,
        ValueDate = new DateOnly(2027, 1, 15),
    };
}