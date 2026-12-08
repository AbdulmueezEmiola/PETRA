using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Petra.Contracts.Events;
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

            using var doc = JsonDocument.Parse(result.Message.Value);
            var root = doc.RootElement;
            var type = root.GetProperty("type").GetString();
            var data = root.GetProperty("data");

            await using var scope = services.CreateAsyncScope();
            var projector = scope.ServiceProvider.GetRequiredService<ExceptionQueueProjector>();

            if (type == EventTypes.ExceptionRaised)
            {
                await projector.OnExceptionRaisedAsync(
                    data.GetProperty("exceptionId").GetGuid(),
                    root.GetProperty("paymentId").GetGuid(),
                    data.GetProperty("ruleCode").GetString()!,
                    data.GetProperty("severity").GetString()!,   // added in Sprint 3
                    root.GetProperty("occurredAt").GetDateTimeOffset(),
                    ct);
            }
            else if (type == EventTypes.ExceptionResolved)
            {
                await projector.OnExceptionResolvedAsync(
                    data.GetProperty("exceptionId").GetGuid(), ct);
            }

            consumer.Commit(result);
        }
    }
}