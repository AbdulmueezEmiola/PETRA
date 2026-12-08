using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;

namespace Petra.Infrastructure.Messaging;

public sealed class DlqReplayer(
    [FromKeyedServices("rules")] IProducer<string, string> producer)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public async Task ReplayAsync(string dlqPayload, CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(dlqPayload);
        var root = doc.RootElement;
        var topic = root.GetProperty("originalTopic").GetString()!;
        var payload = root.GetProperty("originalPayload").GetString()!;
        var key = root.GetProperty("key").GetString() ?? string.Empty;

        await producer.ProduceAsync(
            topic,
            new Message<string, string> { Key = key, Value = payload },
            ct);
    }
}