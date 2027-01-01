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

    // The container isn't clustered, so it would accept keys that Azure rejects.
    [Fact]
    public void Both_keys_share_a_cluster_slot() =>
        Assert.Equal(
            fx.Redis.HashSlot(RedisExceptionQueue.OpenKey),
            fx.Redis.HashSlot(RedisExceptionQueue.DataKey));

    [Fact]
    public async Task Enqueue_then_list_returns_entry()
    {
        var entry = new OpenExceptionEntry(Guid.NewGuid(), Guid.NewGuid(), "IBAN_CHECKSUM", "High", "INV-1", "DE89****3000", DateTimeOffset.UtcNow);
        await _queue.EnqueueAsync(entry, CancellationToken.None);

        var list = await _queue.ListAsync(0, 10, CancellationToken.None);
        Assert.Contains(list, e => e.ExceptionId == entry.ExceptionId);
    }

    [Fact]
    public async Task High_sorts_before_medium()
    {
        var medium = new OpenExceptionEntry(Guid.NewGuid(), Guid.NewGuid(), "VALUE_DATE", "Medium", "INV-2", "GB82****1111", DateTimeOffset.Parse("2026-12-01T00:00:00Z"));
        var high = new OpenExceptionEntry(Guid.NewGuid(), Guid.NewGuid(), "IBAN_CHECKSUM", "High", "INV-1", "DE89****3000", DateTimeOffset.Parse("2026-12-06T00:00:00Z"));
        await _queue.EnqueueAsync(medium, CancellationToken.None);
        await _queue.EnqueueAsync(high, CancellationToken.None);

        var list = await _queue.ListAsync(0, 10, CancellationToken.None);
        Assert.Equal(high.ExceptionId, list[0].ExceptionId);
        Assert.Equal(medium.ExceptionId, list[1].ExceptionId);
    }

    [Fact]
    public async Task Remove_removes_entry()
    {
        var entry = new OpenExceptionEntry(Guid.NewGuid(), Guid.NewGuid(), "DUPLICATE", "High", "INV-1", "DE89****3000", DateTimeOffset.UtcNow);
        await _queue.EnqueueAsync(entry, CancellationToken.None);

        await _queue.RemoveAsync(entry.ExceptionId, CancellationToken.None);

        var list = await _queue.ListAsync(0, 10, CancellationToken.None);
        Assert.DoesNotContain(list, e => e.ExceptionId == entry.ExceptionId);
    }

    [Fact]
    public async Task Count_returns_the_number_of_enqueued_entries()
    {
        var queue = new RedisExceptionQueue(fx.Redis);
        await queue.EnqueueAsync(new OpenExceptionEntry(
            Guid.NewGuid(), Guid.NewGuid(), "IBAN_CHECKSUM", "High",
            "INV-1", "DE89****3000", DateTimeOffset.UtcNow), CancellationToken.None);
        await queue.EnqueueAsync(new OpenExceptionEntry(
            Guid.NewGuid(), Guid.NewGuid(), "VALUE_DATE", "Medium",
            "INV-2", "GB82****1111", DateTimeOffset.UtcNow), CancellationToken.None);

        var count = await queue.CountAsync(CancellationToken.None);

        Assert.Equal(2, count);
    }
}