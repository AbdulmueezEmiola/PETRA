using System.Text.Json;

namespace Petra.Infrastructure.Audit;

public sealed class AuditProjector(IAuditStore store)
{
    public Task ProjectAsync(
        Guid eventId,
        Guid paymentId,
        string eventType,
        DateTimeOffset occurredAt,
        Guid correlationId,
        JsonElement data,
        CancellationToken ct)
    {
        var doc = new AuditEventDocument
        {
            Id = eventId,
            PaymentId = paymentId,
            EventType = eventType,
            OccurredAt = occurredAt,
            CorrelationId = correlationId,
            Data = data.GetRawText(),
        };

        return store.UpsertAsync(doc, ct);
    }
}