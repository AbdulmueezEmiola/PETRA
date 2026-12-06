// tests/Petra.IntegrationTests/Fakes/FakeKafkaProducer.cs
using Petra.Infrastructure.Messaging;

namespace Petra.IntegrationTests.Fakes;

public sealed class FakeKafkaProducer : IKafkaProducer
{
    public List<(string Topic, string Key, string Payload)> Published { get; } = new();
    public bool ShouldThrow { get; set; }
    public Exception? ThrowThis { get; set; }

    public Task PublishAsync(string topic, string key, string payload, CancellationToken ct)
    {
        if (ShouldThrow)
            throw ThrowThis ?? new InvalidOperationException("Kafka is down");
        Published.Add((topic, key, payload));
        return Task.CompletedTask;
    }
}