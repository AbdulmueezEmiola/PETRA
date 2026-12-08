using Petra.Domain.Payments;

namespace Petra.Domain.Exceptions.Rules;

public sealed class CurrencyRule : IPaymentRule
{
    public string Code => RuleCode.Currency;

    public RuleOutcome? Evaluate(Payment payment, RuleContext context)
    {
        if (!context.AllowedCurrencies.Contains(payment.Currency))
        {
            return new RuleOutcome(
                RuleCode.Currency,
                Severity.Medium,
                RuleMessages.Currency(payment.Currency));
        }

        return null;
    }
}