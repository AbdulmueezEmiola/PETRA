using Petra.Domain.Payments;

namespace Petra.Domain.Exceptions;

public static class DuplicateDetector
{
    public static Payment? FindDuplicate(Payment candidate, IReadOnlyList<Payment> prior)
    {
        return prior.FirstOrDefault(p =>
            p.EndToEndId == candidate.EndToEndId &&
            p.CreditorIban == candidate.CreditorIban &&
            p.Amount == candidate.Amount &&
            p.Currency == candidate.Currency &&
            p.Status != PaymentStatus.Rejected);
    }
}