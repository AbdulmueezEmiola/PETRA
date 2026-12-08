using Petra.Domain.Exceptions;
using Petra.Domain.Exceptions.Rules;
using Petra.Domain.Payments;
using Xunit;

namespace Petra.UnitTests.Domain.Rules;

public sealed class IbanChecksumRuleTests
{
    private static readonly RuleContext EmptyContext = new()
    {
        Now = DateTimeOffset.UtcNow,
        PriorPayments = Array.Empty<Payment>(),
        AllowedCurrencies = new[] { "EUR" },
        AmountLimit = decimal.MaxValue,
        ExpectedPayments = Array.Empty<ExpectedPayment>(),
    };

    [Fact]
    public void Valid_ibans_pass()
    {
        var payment = NewPayment(
            debtor: "GB82WEST12345698765432",
            creditor: "DE89370400440532013000");

        var outcome = new IbanChecksumRule().Evaluate(payment, EmptyContext);

        Assert.Null(outcome);
    }

    [Fact]
    public void Bad_creditor_checksum_fails_with_high_severity()
    {
        var payment = NewPayment(
            debtor: "GB82WEST12345698765432",
            creditor: "DE00370400440532013000"); // check digits 00 are wrong

        var outcome = new IbanChecksumRule().Evaluate(payment, EmptyContext);

        Assert.NotNull(outcome);
        Assert.Equal(RuleCode.IbanChecksum, outcome!.RuleCode);
        Assert.Equal(Severity.High, outcome.Severity);
    }

    [Fact]
    public void Bad_debtor_checksum_fails()
    {
        var payment = NewPayment(
            debtor: "GB00WEST12345698765432",
            creditor: "DE89370400440532013000");

        var outcome = new IbanChecksumRule().Evaluate(payment, EmptyContext);

        Assert.NotNull(outcome);
        Assert.Equal(RuleCode.IbanChecksum, outcome!.RuleCode);
    }

    private static Payment NewPayment(string debtor, string creditor) => new()
    {
        PaymentId = Guid.NewGuid(),
        EndToEndId = "INV-1",
        DebtorIban = debtor,
        CreditorIban = creditor,
        Amount = 1m,
        Currency = "EUR",
        ValueDate = new DateOnly(2027, 1, 15),
    };
}