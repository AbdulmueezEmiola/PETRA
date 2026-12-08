using Petra.Infrastructure.Queue;
using Petra.IntegrationTests.Fixtures;
using Xunit;

namespace Petra.IntegrationTests.Queue;

[Collection(RedisCollection.Name)]
public sealed class RedisExceptionQueueTests(RedisFixture fx) : IAsyncLifetime
{
    private RedisExceptionQueue _queue = null!;

    public async Task InitializeAsync()
    {
        await fx.ClearAsync();
        _queue = new RedisExceptionQueue(fx.Redis);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Enqueue_then_list_returns_entry()
    {
        var entry = new OpenExceptionEntry(Guid.NewGuid(), Guid.NewGuid(), "IBAN_CHECKSUM", "High", DateTimeOffset.UtcNow);
        await _queue.EnqueueAsync(entry, CancellationToken.None);

        var list = await _queue.ListAsync(0, 10, CancellationToken.None);
        Assert.Contains(list, e => e.ExceptionId == entry.ExceptionId);
    }

    [Fact]
    public async Task High_sorts_before_medium()
    {
        var medium = new OpenExceptionEntry(Guid.NewGuid(), Guid.NewGuid(), "VALUE_DATE", "Medium", DateTimeOffset.Parse("2026-12-01T00:00:00Z"));
        var high = new OpenExceptionEntry(Guid.NewGuid(), Guid.NewGuid(), "IBAN_CHECKSUM", "High", DateTimeOffset.Parse("2026-12-06T00:00:00Z"));
        await _queue.EnqueueAsync(medium, CancellationToken.None);
        await _queue.EnqueueAsync(high, CancellationToken.None);

        var list = await _queue.ListAsync(0, 10, CancellationToken.None);
        Assert.Equal(high.ExceptionId, list[0].ExceptionId);
        Assert.Equal(medium.ExceptionId, list[1].ExceptionId);
    }

    [Fact]
    public async Task Remove_removes_entry()
    {
        var entry = new OpenExceptionEntry(Guid.NewGuid(), Guid.NewGuid(), "DUPLICATE", "High", DateTimeOffset.UtcNow);
        await _queue.EnqueueAsync(entry, CancellationToken.None);

        await _queue.RemoveAsync(entry.ExceptionId, CancellationToken.None);

        var list = await _queue.ListAsync(0, 10, CancellationToken.None);
        Assert.DoesNotContain(list, e => e.ExceptionId == entry.ExceptionId);
    }
}