using Petra.Domain.Payments;

namespace Petra.Domain.Exceptions.Rules;

public sealed class DuplicateRule : IPaymentRule
{
    public string Code => RuleCode.Duplicate;

    public RuleOutcome? Evaluate(Payment payment, RuleContext context)
    {
        var duplicate = DuplicateDetector.FindDuplicate(payment, context.PriorPayments);
        if (duplicate is null)
            return null;

        return new RuleOutcome(
            RuleCode.Duplicate,
            Severity.High,
            RuleMessages.Duplicate(payment.EndToEndId));
    }
}