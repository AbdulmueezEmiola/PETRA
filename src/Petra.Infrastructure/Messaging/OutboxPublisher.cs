using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Petra.Infrastructure.Persistence;

namespace Petra.Infrastructure.Messaging;

public sealed class OutboxPublisher(
    IServiceProvider services,
    IKafkaProducer producer,
    ILogger<OutboxPublisher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await ProcessOnceAsync(ct);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Outbox publisher loop failed");
            }
            await Task.Delay(TimeSpan.FromSeconds(1), ct);
        }
    }

    internal async Task<int> ProcessOnceAsync(CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PetraDbContext>();

        var pending = await db.Outbox
            .Where(x => x.PublishedAt == null)
            .OrderBy(x => x.Sequence)
            .Take(100)
            .ToListAsync(ct);

        var count = 0;
        foreach (var row in pending)
        {
            await producer.PublishAsync(row.Topic, row.Key, row.Payload, row.TraceContext, ct);
            row.PublishedAt = DateTimeOffset.UtcNow;
            count++;
        }

        if (count > 0) await db.SaveChangesAsync(ct);
        return count;
    }
}