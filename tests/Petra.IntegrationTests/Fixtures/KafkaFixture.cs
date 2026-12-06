using Testcontainers.Kafka;

namespace Petra.IntegrationTests.Fixtures;

public sealed class KafkaFixture : IAsyncLifetime
{
    public KafkaContainer Kafka { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Kafka = new KafkaBuilder("apache/kafka:4.3.1")
            .Build();
        await Kafka.StartAsync();
    }

    public async Task DisposeAsync()
    {
        await Kafka.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class KafkaCollection : ICollectionFixture<KafkaFixture>
{
    public const string Name = "Kafka";
}