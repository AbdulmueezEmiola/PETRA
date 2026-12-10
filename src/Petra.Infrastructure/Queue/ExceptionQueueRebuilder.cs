using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Petra.Domain.Payments;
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
        // The queue's size is the probe: if it's empty, rebuild from SQL.
        var count = await queue.CountAsync(ct);
        if (count > 0) return;

        var open = await db.Set<ExceptionEntity>()
            .AsNoTracking()
            .Where(e => e.Status == "Open")
            .Join(db.Payments.AsNoTracking(),
                e => e.PaymentId, p => p.PaymentId,
                (e, p) => new
                {
                    e.ExceptionId,
                    e.PaymentId,
                    e.RuleCode,
                    e.Severity,
                    e.RaisedAt,
                    p.EndToEndId,
                    p.CreditorIban,
                })
            .ToListAsync(ct);

        var entries = open.Select(x => new OpenExceptionEntry(
            x.ExceptionId,
            x.PaymentId,
            x.RuleCode,
            x.Severity,
            x.EndToEndId,
            IbanMasker.Mask(x.CreditorIban),
            x.RaisedAt)).ToList();

        foreach (var entry in entries)
            await queue.EnqueueAsync(entry, ct);

        logger.LogInformation("Rebuilt exception queue from SQL: {Count} entries.", entries.Count);
    }
}