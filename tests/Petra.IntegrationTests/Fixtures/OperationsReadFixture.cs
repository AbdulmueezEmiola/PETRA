using Xunit;

namespace Petra.IntegrationTests.Fixtures;

public sealed class OperationsReadFixture : IAsyncLifetime
{
    public SQLFixture Sql { get; } = new();
    public RedisFixture Redis { get; } = new();
    public CosmosFixture Cosmos { get; } = new();

    public async Task InitializeAsync()
    {
        await Task.WhenAll(
            Sql.InitializeAsync(),
            Redis.InitializeAsync(),
            Cosmos.InitializeAsync());
    }

    public async Task DisposeAsync()
    {
        await Task.WhenAll(
            Sql.DisposeAsync(),
            Redis.DisposeAsync(),
            Cosmos.DisposeAsync());
    }
}

[CollectionDefinition(Name)]
public sealed class OperationsReadCollection : ICollectionFixture<OperationsReadFixture>
{
    public const string Name = "OperationsRead";
}