using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Petra.Contracts.Events;
using Petra.Infrastructure.CoreBanking;
using Petra.Infrastructure.Messaging;

namespace Petra.Processing.Functions;

public sealed class CoreBankingPosterHost(
    IServiceProvider services,
    [FromKeyedServices("corebanking")] IConsumer<string, string> consumer,
    ILogger<CoreBankingPosterHost> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        consumer.Subscribe(EventTypes.PaymentCleared);
        while (!ct.IsCancellationRequested)
        {
            ConsumeResult<string, string>? result;
            try { result = consumer.Consume(ct); }
            catch (OperationCanceledException) { break; }
            catch (ConsumeException ex) { logger.LogError(ex, "Consume failed"); continue; }
            if (result is null) continue;

            var envelope = JsonSerializer.Deserialize<EventEnvelope<PaymentCleared>>(result.Message.Value, Json);
            if (envelope is null)
            {
                logger.LogWarning("Null envelope on {Topic}:{Partition}:{Offset}", result.Topic, result.Partition, result.Offset);
                consumer.Commit(result);
                continue;
            }

            using var activity = KafkaTraceContext.StartConsumerActivity(result.Topic, result.Message.Headers);

            await using var scope = services.CreateAsyncScope();
            var client = scope.ServiceProvider.GetRequiredService<ICoreBankingClient>();

            try
            {
                await client.PostAsync(new CoreBankingPostRequest(
                    envelope.PaymentId,
                    envelope.Data.EndToEndId,
                    envelope.Data.Amount,
                    envelope.Data.Currency,
                    IdempotencyKey: envelope.EventId),
                ct);

                consumer.Commit(result);
            }
            catch (Exception ex)
            {
                logger.LogError(ex,
                    "Core banking post failed for event {EventId}; not committing (will redeliver).",
                    envelope.EventId);
            }
        }
    }
}