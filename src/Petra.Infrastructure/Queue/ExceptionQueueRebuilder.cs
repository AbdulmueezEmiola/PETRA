using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Persistence.Entities;

namespace Petra.Infrastructure.Queue;

public sealed class ExceptionQueueRebuilder(
    PetraDbContext db,
    IExceptionQueue queue,
    ILogger<ExceptionQueueRebuilder> logger)
{
    public async Task RebuildIfEmptyAsync(CancellationToken ct)
    {
        // The queue's CountAsync isn't on the interface; use a ListAsync probe.
        // If the first page is empty, the queue is empty.
        var probe = await queue.ListAsync(0, 1, ct);
        if (probe.Count > 0) return;

        var open = await db.Set<ExceptionEntity>()
            .Where(e => e.Status == "Open")
            .Select(e => new OpenExceptionEntry(
                e.ExceptionId, e.PaymentId, e.RuleCode, e.Severity, e.RaisedAt))
            .ToListAsync(ct);

        foreach (var entry in open)
            await queue.EnqueueAsync(entry, ct);

        logger.LogInformation("Rebuilt exception queue from SQL: {Count} entries.", open.Count);
    }
}