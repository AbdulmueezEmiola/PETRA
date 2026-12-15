using System.Text;
using Confluent.Kafka;

namespace Petra.Infrastructure.Messaging;

public sealed class KafkaProducer(IProducer<string, string> producer) : IKafkaProducer, IDisposable
{
    public async Task PublishAsync(string topic, string key, string payload, string? traceContext, CancellationToken ct)
    {
        var message = new Message<string, string> { Key = key, Value = payload };
        if (traceContext is not null)
        {
            message.Headers = new Headers { { KafkaTraceContext.HeaderKey, Encoding.UTF8.GetBytes(traceContext) } };
        }

        await producer.ProduceAsync(topic, message, ct);
    }

    public void Dispose() => producer.Dispose();
}