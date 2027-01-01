using Petra.Infrastructure.Queue;
using StackExchange.Redis;
using Testcontainers.Redis;
using Xunit;

namespace Petra.IntegrationTests.Fixtures;

public sealed class RedisFixture : IAsyncLifetime
{
    public IConnectionMultiplexer Redis { get; private set; } = null!;
    private RedisContainer _container = null!;

    public async Task InitializeAsync()
    {
        _container = new RedisBuilder().Build();
        await _container.StartAsync();
        Redis = await ConnectionMultiplexer.ConnectAsync(_container.GetConnectionString());
    }

    public async Task ClearAsync()
    {
        var db = Redis.GetDatabase();
        await db.KeyDeleteAsync(RedisExceptionQueue.OpenKey);
        await db.KeyDeleteAsync(RedisExceptionQueue.DataKey);
    }

    public async Task DisposeAsync()
    {
        await Redis.DisposeAsync();
        await _container.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class RedisCollection : ICollectionFixture<RedisFixture>
{
    public const string Name = "Redis";
}