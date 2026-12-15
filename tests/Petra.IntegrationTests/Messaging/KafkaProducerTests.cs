using Confluent.Kafka;
using Petra.Infrastructure.Messaging;
using Petra.IntegrationTests.Fixtures;
using Xunit;

namespace Petra.IntegrationTests.Messaging;

[Collection(KafkaCollection.Name)]
public sealed class KafkaProducerTests(KafkaFixture fx)
{
    [Fact]
    public async Task Publish_then_consume_roundtrips_key_and_payload()
    {
        // Unique topic per test run — no shared state, no leftover messages
        var topic = $"test-{Guid.NewGuid():N}";
        var bootstrap = fx.Kafka.GetBootstrapAddress();
        await CreateTopicAsync(bootstrap, topic);

        using var rawProducer = new ProducerBuilder<string, string>(
            new ProducerConfig { BootstrapServers = bootstrap }).Build();
        var producer = new KafkaProducer(rawProducer);

        var key = Guid.NewGuid().ToString();
        var payload = $$"""{"eventId":"{{Guid.NewGuid()}}","type":"payment.received"}""";
        var traceContext = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01";
        await producer.PublishAsync(topic, key, payload, traceContext, CancellationToken.None);

        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = bootstrap,
            GroupId = $"test-{Guid.NewGuid()}",
            AutoOffsetReset = AutoOffsetReset.Earliest,
        }).Build();
        consumer.Subscribe(topic);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        ConsumeResult<string, string>? result = null;
        while (result is null && !cts.IsCancellationRequested)
        {
            var cr = consumer.Consume(cts.Token);
            if (cr?.Message.Key == key) result = cr;
        }

        Assert.NotNull(result);
        Assert.Equal(payload, result!.Message.Value);
        Assert.True(result.Message.Headers.TryGetLastBytes("traceparent", out var header));
        Assert.Equal(traceContext, System.Text.Encoding.UTF8.GetString(header));
    }

    private static async Task CreateTopicAsync(string bootstrap, string topic)
    {
        using var admin = new AdminClientBuilder(
            new AdminClientConfig { BootstrapServers = bootstrap }).Build();
        await admin.CreateTopicsAsync(new[]
        {
            new Confluent.Kafka.Admin.TopicSpecification
            {
                Name = topic,
                NumPartitions = 1,
                ReplicationFactor = 1,
            },
        });
    }
}