using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Petra.Contracts.Events;
using Petra.Infrastructure.Audit;
using Petra.Infrastructure.Messaging;

namespace Petra.Processing.Functions;

public sealed class AuditProjectionHost(
    IServiceProvider services,
    [FromKeyedServices("audit")] IConsumer<string, string> consumer,
    ILogger<AuditProjectionHost> logger) : BackgroundService
{
    private static readonly string[] Topics =
    {
        EventTypes.PaymentReceived,
        EventTypes.PaymentCleared,
        EventTypes.ExceptionRaised,
        EventTypes.ExceptionResolved,
    };

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        consumer.Subscribe(Topics);
        while (!ct.IsCancellationRequested)
        {
            ConsumeResult<string, string>? result;
            try { result = consumer.Consume(ct); }
            catch (OperationCanceledException) { break; }
            catch (ConsumeException ex) { logger.LogError(ex, "Consume failed"); continue; }
            if (result is null) continue;

            using var activity = KafkaTraceContext.StartConsumerActivity(result.Topic, result.Message.Headers);

            EventEnvelope<JsonElement>? envelope;
            try
            {
                envelope = JsonSerializer.Deserialize<EventEnvelope<JsonElement>>(result.Message.Value, Json);
            }
            catch (JsonException ex)
            {
                logger.LogError(ex, "Malformed envelope on {Topic}:{Partition}:{Offset}",
                    result.Topic, result.Partition, result.Offset);
                continue;
            }

            if (envelope is null)
            {
                logger.LogWarning("Null envelope on {Topic}:{Partition}:{Offset}",
                    result.Topic, result.Partition, result.Offset);
                continue;
            }

            if (envelope.Data.ValueKind is JsonValueKind.Undefined)
            {
                logger.LogWarning("Envelope missing data payload on {Topic}:{Partition}:{Offset}; skipping",
                    result.Topic, result.Partition, result.Offset);
                consumer.Commit(result);
                continue;
            }

            await using var scope = services.CreateAsyncScope();
            var projector = scope.ServiceProvider.GetRequiredService<AuditProjector>();

            await projector.ProjectAsync(
                envelope.EventId,
                envelope.PaymentId,
                envelope.Type,
                envelope.OccurredAt,
                envelope.CorrelationId,
                envelope.Data,
                ct);

            consumer.Commit(result);
        }
    }
}