using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Petra.Contracts.Events;
using Petra.Infrastructure.Messaging;
using Petra.Infrastructure.Queue;

namespace Petra.Processing.Functions;

public sealed class ExceptionQueueProjectionHost(
    IServiceProvider services,
    [FromKeyedServices("queue")] IConsumer<string, string> consumer,
    ILogger<ExceptionQueueProjectionHost> logger) : BackgroundService
{
    private static readonly string[] Topics = { EventTypes.ExceptionRaised, EventTypes.ExceptionResolved };
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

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

            using var doc = JsonDocument.Parse(result.Message.Value);
            var root = doc.RootElement;
            var type = root.GetProperty("type").GetString();

            await using var scope = services.CreateAsyncScope();
            var projector = scope.ServiceProvider.GetRequiredService<ExceptionQueueProjector>();

            if (type == EventTypes.ExceptionRaised)
            {
                var envelope = JsonSerializer.Deserialize<EventEnvelope<ExceptionRaised>>(result.Message.Value, Json);
                if (envelope is null)
                {
                    logger.LogWarning("Null envelope on {Topic}:{Partition}:{Offset}",
                        result.Topic, result.Partition, result.Offset);
                    continue;
                }

                await projector.OnExceptionRaisedAsync(
                    envelope.Data.ExceptionId,
                    envelope.PaymentId,
                    envelope.Data.RuleCode,
                    envelope.Data.Severity,
                    envelope.Data.EndToEndId,
                    envelope.Data.CreditorIbanMasked,
                    envelope.OccurredAt,
                    ct);
            }
            else if (type == EventTypes.ExceptionResolved)
            {
                var envelope = JsonSerializer.Deserialize<EventEnvelope<ExceptionResolved>>(result.Message.Value, Json);
                if (envelope is null)
                {
                    logger.LogWarning("Null envelope on {Topic}:{Partition}:{Offset}",
                        result.Topic, result.Partition, result.Offset);
                    continue;
                }

                await projector.OnExceptionResolvedAsync(envelope.Data.ExceptionId, ct);
            }

            consumer.Commit(result);
        }
    }
}