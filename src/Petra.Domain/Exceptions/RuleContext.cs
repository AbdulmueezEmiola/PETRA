using Petra.Domain.Payments;

namespace Petra.Domain.Exceptions;

public sealed class RuleContext
{
    public required DateTimeOffset Now { get; init; }
    public required IReadOnlyList<Payment> PriorPayments { get; init; }
    public required IReadOnlyCollection<string> AllowedCurrencies { get; init; }
    public required decimal AmountLimit { get; init; }
    public required IReadOnlyCollection<ExpectedPayment> ExpectedPayments { get; init; }
}

public sealed record ExpectedPayment(string EndToEndId, decimal Amount, string Currency);