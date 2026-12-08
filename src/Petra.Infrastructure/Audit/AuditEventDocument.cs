using Newtonsoft.Json;

namespace Petra.Infrastructure.Audit;

public sealed class AuditEventDocument
{
    [JsonProperty("id")]
    public required Guid Id { get; init; }

    [JsonProperty("paymentId")]
    public required Guid PaymentId { get; init; }

    [JsonProperty("eventType")]
    public required string EventType { get; init; }

    [JsonProperty("occurredAt")]
    public required DateTimeOffset OccurredAt { get; init; }

    [JsonProperty("correlationId")]
    public required Guid CorrelationId { get; init; }

    [JsonProperty("data")]
    public required string Data { get; init; }
}