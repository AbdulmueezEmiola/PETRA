using Petra.Domain.Payments;

namespace Petra.Domain.Exceptions.Rules;

public sealed class IbanChecksumRule : IPaymentRule
{
    public string Code => RuleCode.IbanChecksum;

    public RuleOutcome? Evaluate(Payment payment, RuleContext context)
    {
        if (!IbanValidator.IsValidChecksum(payment.CreditorIban))
        {
            return new RuleOutcome(
                RuleCode.IbanChecksum,
                Severity.High,
                RuleMessages.IbanChecksum(payment.CreditorIban));
        }

        if (!IbanValidator.IsValidChecksum(payment.DebtorIban))
        {
            return new RuleOutcome(
                RuleCode.IbanChecksum,
                Severity.High,
                RuleMessages.IbanChecksum(payment.DebtorIban));
        }

        return null;
    }
}