using Testcontainers.Azurite;
using Testcontainers.Kafka;
using Testcontainers.MsSql;
using Xunit;

namespace Petra.IntegrationTests.Fixtures;

public sealed class AllContainersFixture : IAsyncLifetime
{
    private readonly SQLFixture _sql = new();
    private readonly AzuriteContainerFixture _azurite = new();
    private readonly KafkaFixture _kafka = new();

    public MsSqlContainer Sql => _sql.Sql;
    public AzuriteContainer Azurite => _azurite.Azurite;
    public KafkaContainer Kafka => _kafka.Kafka;

    public async Task InitializeAsync()
    {
        await Task.WhenAll(
            _sql.InitializeAsync(),
            _azurite.InitializeAsync(),
            _kafka.InitializeAsync());
    }

    public async Task DisposeAsync()
    {
        await Task.WhenAll(
            _sql.DisposeAsync(),
            _azurite.DisposeAsync(),
            _kafka.DisposeAsync());
    }
}

[CollectionDefinition(Name)]
public sealed class AllContainersCollection : ICollectionFixture<AllContainersFixture>
{
    public const string Name = "AllContainers";
}