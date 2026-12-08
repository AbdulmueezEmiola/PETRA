using Petra.Domain.Payments;

namespace Petra.Domain.Exceptions.Rules;

public sealed class ReconMismatchRule : IPaymentRule
{
    public string Code => RuleCode.ReconMismatch;

    public RuleOutcome? Evaluate(Payment payment, RuleContext context)
    {
        var expected = context.ExpectedPayments
            .FirstOrDefault(e => e.EndToEndId == payment.EndToEndId);

        if (expected is null || expected.Amount != payment.Amount)
        {
            return new RuleOutcome(
                RuleCode.ReconMismatch,
                Severity.Medium,
                RuleMessages.ReconMismatch(payment.EndToEndId));
        }

        return null;
    }
}