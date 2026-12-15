namespace Petra.Infrastructure.Messaging;

public interface IKafkaProducer
{
    Task PublishAsync(string topic, string key, string payload, string? traceContext, CancellationToken ct);
}