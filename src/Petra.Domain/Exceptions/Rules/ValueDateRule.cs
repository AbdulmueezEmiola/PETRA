using Petra.Domain.Payments;

namespace Petra.Domain.Exceptions.Rules;

public sealed class ValueDateRule : IPaymentRule
{
    private const int MaxDaysAhead = 30;

    public string Code => RuleCode.ValueDate;

    public RuleOutcome? Evaluate(Payment payment, RuleContext context)
    {
        var today = DateOnly.FromDateTime(context.Now.UtcDateTime);
        var maxDate = today.AddDays(MaxDaysAhead);

        if (payment.ValueDate < today)
        {
            return new RuleOutcome(
                RuleCode.ValueDate,
                Severity.Medium,
                RuleMessages.ValueDate(payment.ValueDate, today));
        }

        if (payment.ValueDate > maxDate)
        {
            return new RuleOutcome(
                RuleCode.ValueDate,
                Severity.Medium,
                RuleMessages.ValueDate(payment.ValueDate, today));
        }

        return null;
    }
}