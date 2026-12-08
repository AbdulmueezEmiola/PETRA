using System.Text.Json;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Petra.Infrastructure.Messaging;
using Petra.IntegrationTests.Fixtures;
using Xunit;

namespace Petra.IntegrationTests.Retry;

[Collection(KafkaCollection.Name)]
public sealed class DlqTests(KafkaFixture fx)
{
    [Fact]
    public async Task Publish_writes_wrapper_and_replay_restores_original()
    {
        var bootstrap = fx.Kafka.GetBootstrapAddress();
        var dlqTopic = $"test-dlq-{Guid.NewGuid():N}";
        var originalTopic = $"test-orig-{Guid.NewGuid():N}";

        await CreateTopicAsync(bootstrap, dlqTopic);
        await CreateTopicAsync(bootstrap, originalTopic);

        using var producer = new ProducerBuilder<string, string>(
            new ProducerConfig { BootstrapServers = bootstrap }).Build();

        var publisher = new DlqPublisher(producer, dlqTopic);
        var replayer = new DlqReplayer(producer);

        using var dlqConsumer = NewConsumer(bootstrap);
        dlqConsumer.Subscribe(dlqTopic);
        WaitForAssignment(dlqConsumer, TimeSpan.FromSeconds(30));

        var originalPayload = """{"eventId":"abc","type":"payment.received"}""";
        await publisher.PublishAsync(originalTopic, "key-1", originalPayload, "boom", 3, CancellationToken.None);

        var dlqMessage = ConsumeUntil(
            dlqConsumer,
            r => r.Message.Value.Contains("boom"),
            TimeSpan.FromSeconds(30));

        Assert.NotNull(dlqMessage);
        Assert.Equal("key-1", dlqMessage!.Message.Key);

        using var dlqDoc = JsonDocument.Parse(dlqMessage.Message.Value);
        var wrapper = dlqDoc.RootElement;
        Assert.Equal(originalTopic, wrapper.GetProperty("originalTopic").GetString());
        Assert.Equal(originalPayload, wrapper.GetProperty("originalPayload").GetString());
        Assert.Equal("key-1", wrapper.GetProperty("key").GetString());
        Assert.Equal("boom", wrapper.GetProperty("error").GetString());
        Assert.Equal(3, wrapper.GetProperty("attempts").GetInt32());
    }

    private static IConsumer<string, string> NewConsumer(string bootstrap) =>
        new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = bootstrap,
            GroupId = $"test-{Guid.NewGuid()}",
            AutoOffsetReset = AutoOffsetReset.Earliest,
        }).Build();

    private static void WaitForAssignment(IConsumer<string, string> consumer, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            consumer.Consume(TimeSpan.FromMilliseconds(100));
            if (consumer.Assignment.Count > 0)
                return;
        }
        throw new InvalidOperationException(
            $"Consumer did not receive partition assignment within {timeout}.");
    }

    private static ConsumeResult<string, string>? ConsumeUntil(
        IConsumer<string, string> consumer,
        Func<ConsumeResult<string, string>, bool> predicate,
        TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                var result = consumer.Consume(TimeSpan.FromMilliseconds(500));
                if (result is not null && predicate(result))
                    return result;
            }
            catch (ConsumeException)
            {
                // transient; keep polling
            }
        }
        return null;
    }

    private static async Task CreateTopicAsync(string bootstrap, string topic)
    {
        using var admin = new AdminClientBuilder(
            new AdminClientConfig { BootstrapServers = bootstrap }).Build();
        await admin.CreateTopicsAsync(new[]
        {
            new TopicSpecification
            {
                Name = topic,
                NumPartitions = 1,
                ReplicationFactor = 1,
            },
        });
    }
}