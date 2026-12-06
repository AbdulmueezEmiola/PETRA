namespace Petra.Contracts.Events;

public sealed record EventEnvelope<T>(
    Guid EventId,
    string Type,
    int Version,
    DateTimeOffset OccurredAt,
    Guid CorrelationId,
    Guid PaymentId,
    T Data);