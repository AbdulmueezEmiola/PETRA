// src/Petra.Infrastructure/Messaging/DlqPublisher.cs
using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;

namespace Petra.Infrastructure.Messaging;

public sealed class DlqPublisher(
    [FromKeyedServices("dlq")] IProducer<string, string> producer,
    string dlqTopic = "payment.dlq")
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public async Task PublishAsync(
        string originalTopic,
        string key,
        string payload,
        string error,
        int attempts,
        CancellationToken ct)
    {
        var wrapper = new
        {
            originalTopic,
            key,
            originalPayload = payload,
            error,
            attempts,
            failedAt = DateTimeOffset.UtcNow,
        };

        await producer.ProduceAsync(
            dlqTopic,
            new Message<string, string>
            {
                Key = key,
                Value = JsonSerializer.Serialize(wrapper, Json),
            },
            ct);
    }
}