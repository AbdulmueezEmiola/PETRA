using Xunit;

namespace Petra.IntegrationTests.Fixtures;

public sealed class McpFixture : IAsyncLifetime
{
    public SQLFixture Sql { get; } = new();
    public RedisFixture Redis { get; } = new();

    public async Task InitializeAsync()
    {
        await Task.WhenAll(
            Sql.InitializeAsync(),
            Redis.InitializeAsync());
    }

    public async Task DisposeAsync()
    {
        await Task.WhenAll(
            Sql.DisposeAsync(),
            Redis.DisposeAsync());
    }
}

[CollectionDefinition(Name)]
public sealed class McpCollection : ICollectionFixture<McpFixture>
{
    public const string Name = "Mcp";
}
