using Petra.Domain.Payments;

namespace Petra.Domain.Exceptions;

public interface IPaymentRule
{
    string Code { get; }
    RuleOutcome? Evaluate(Payment payment, RuleContext context);
}