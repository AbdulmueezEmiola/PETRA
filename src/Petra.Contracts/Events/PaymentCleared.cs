namespace Petra.Contracts.Events;

public sealed record PaymentCleared(
    Guid PaymentId,
    string EndToEndId,
    decimal Amount,
    string Currency);