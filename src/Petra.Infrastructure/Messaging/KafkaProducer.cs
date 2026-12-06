using Confluent.Kafka;

namespace Petra.Infrastructure.Messaging;

public sealed class KafkaProducer(IProducer<string, string> producer) : IKafkaProducer, IDisposable
{
    public async Task PublishAsync(string topic, string key, string payload, CancellationToken ct)
    {
        await producer.ProduceAsync(topic,
            new Message<string, string> { Key = key, Value = payload }, ct);
    }

    public void Dispose() => producer.Dispose();
}