using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Petra.Contracts.Events;
using Petra.Infrastructure.Messaging;
using Petra.Processing.Functions.Handlers;
using Petra.Processing.Functions.Retry;

namespace Petra.Processing.Functions;

public sealed class KafkaConsumerHost(
    IServiceProvider services,
    [FromKeyedServices("rules")] IConsumer<string, string> consumer,
    RetryPolicy retryPolicy,
    ILogger<KafkaConsumerHost> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        consumer.Subscribe(EventTypes.PaymentReceived);
        while (!ct.IsCancellationRequested)
        {
            ConsumeResult<string, string>? result;
            try { result = consumer.Consume(ct); }
            catch (OperationCanceledException) { break; }
            catch (ConsumeException ex) { logger.LogError(ex, "Consume failed"); continue; }
            if (result is null) continue;

            using var activity = KafkaTraceContext.StartConsumerActivity(result.Topic, result.Message.Headers);
            await ProcessWithRetryAsync(result, ct);
            consumer.Commit(result);
        }
    }

    private async Task ProcessWithRetryAsync(ConsumeResult<string, string> result, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= retryPolicy.MaxAttempts; attempt++)
        {
            try
            {
                await using var scope = services.CreateAsyncScope();
                var handler = scope.ServiceProvider.GetRequiredService<IEventHandler<PaymentReceived>>();
                var envelope = JsonSerializer.Deserialize<EventEnvelope<PaymentReceived>>(result.Message.Value, Json);
                if (envelope is null)
                {
                    logger.LogWarning("Null envelope on {Topic}:{Partition}:{Offset}; sending to DLQ",
                        result.Topic, result.Partition, result.Offset);
                    await DeadLetterAsync(result, "Null envelope", attempt, ct);
                    return;
                }

                var outcome = await handler.HandleAsync(envelope, ct);
                logger.LogInformation("Event {EventId} → {Outcome}", envelope.EventId, outcome);
                return;
            }
            catch (Exception ex) when (retryPolicy.IsPermanent(ex))
            {
                logger.LogError(ex,
                    "Permanent failure on {Topic}:{Partition}:{Offset}; sending to DLQ",
                    result.Topic, result.Partition, result.Offset);
                await DeadLetterAsync(result, ex.Message, attempt, ct);
                return;
            }
            catch (Exception ex) when (attempt < retryPolicy.MaxAttempts && retryPolicy.IsTransient(ex))
            {
                var delay = retryPolicy.DelayFor(attempt);
                logger.LogWarning(ex,
                    "Transient failure (attempt {Attempt}/{Max}) on {Topic}:{Partition}:{Offset}; retrying in {Delay}",
                    attempt, retryPolicy.MaxAttempts, result.Topic, result.Partition, result.Offset, delay);
                await Task.Delay(delay, ct);
            }
            catch (Exception ex)
            {
                // Attempts exhausted, or an unknown exception on the last attempt.
                logger.LogError(ex,
                    "Failure (attempt {Attempt}/{Max}) on {Topic}:{Partition}:{Offset}; sending to DLQ",
                    attempt, retryPolicy.MaxAttempts, result.Topic, result.Partition, result.Offset);
                await DeadLetterAsync(result, ex.Message, attempt, ct);
                return;
            }
        }
    }

    private async Task DeadLetterAsync(
        ConsumeResult<string, string> result,
        string error,
        int attempts,
        CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var dlq = scope.ServiceProvider.GetRequiredService<DlqPublisher>();
        await dlq.PublishAsync(
            result.Topic,
            result.Message.Key,
            result.Message.Value,
            error,
            attempts,
            ct);
    }
}