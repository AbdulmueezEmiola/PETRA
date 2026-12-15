// tests/Petra.IntegrationTests/Fakes/FakeKafkaProducer.cs
using Petra.Infrastructure.Messaging;

namespace Petra.IntegrationTests.Fakes;

public sealed class FakeKafkaProducer : IKafkaProducer
{
    public List<(string Topic, string Key, string Payload, string? TraceContext)> Published { get; } = new();
    public bool ShouldThrow { get; set; }
    public Exception? ThrowThis { get; set; }

    public Task PublishAsync(string topic, string key, string payload, string? traceContext, CancellationToken ct)
    {
        if (ShouldThrow)
            throw ThrowThis ?? new InvalidOperationException("Kafka is down");
        Published.Add((topic, key, payload, traceContext));
        return Task.CompletedTask;
    }
}