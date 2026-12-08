using Petra.Domain.Payments;

namespace Petra.Domain.Exceptions.Rules;

public sealed class AmountLimitRule : IPaymentRule
{
    public string Code => RuleCode.AmountLimit;

    public RuleOutcome? Evaluate(Payment payment, RuleContext context)
    {
        if (payment.Amount > context.AmountLimit)
        {
            return new RuleOutcome(
                RuleCode.AmountLimit,
                Severity.High,
                RuleMessages.AmountLimit(payment.Amount, context.AmountLimit));
        }

        return null;
    }
}