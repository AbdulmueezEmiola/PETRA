using Microsoft.Azure.Cosmos;
using Testcontainers.CosmosDb;
using Xunit;

namespace Petra.IntegrationTests.Fixtures;

public sealed class CosmosFixture : IAsyncLifetime
{
    public Container Container { get; private set; } = null!;
    private CosmosDbContainer _cosmos = null!;
    private CosmosClient _client = null!;

    public async Task InitializeAsync()
    {
        _cosmos = new CosmosDbBuilder("mcr.microsoft.com/cosmosdb/linux/azure-cosmos-emulator:vnext-preview")
            .Build();

        await _cosmos.StartAsync();

        // Test-only: the emulator's self-signed cert is bypassed via the
        // container's HttpClient. Production uses a trusted certificate.
        _client = new CosmosClient(
            _cosmos.GetConnectionString(),
            new CosmosClientOptions
            {
                ConnectionMode = ConnectionMode.Gateway,
                HttpClientFactory = () => _cosmos.HttpClient,
            });

        var db = await _client.CreateDatabaseIfNotExistsAsync("petra");
        Container = await db.Database.CreateContainerIfNotExistsAsync("audit", "/paymentId");
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _cosmos.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class CosmosCollection : ICollectionFixture<CosmosFixture>
{
    public const string Name = "Cosmos";
}