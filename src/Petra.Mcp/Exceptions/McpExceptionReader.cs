using Microsoft.EntityFrameworkCore;
using Petra.Infrastructure.Persistence;

namespace Petra.Mcp.Exceptions;

public sealed class McpExceptionReader(PetraDbContext db)
{
    public async Task<ExceptionSnapshot?> GetAsync(Guid exceptionId, CancellationToken ct)
    {
        var exception = await db.Exceptions
            .AsNoTracking()
            .SingleOrDefaultAsync(e => e.ExceptionId == exceptionId, ct);
        if (exception is null) return null;

        var payment = await db.Payments
            .AsNoTracking()
            .SingleAsync(p => p.PaymentId == exception.PaymentId, ct);

        var clientId = await db.PaymentFiles
            .AsNoTracking()
            .Where(f => f.FileId == payment.FileId)
            .Select(f => f.ClientId)
            .SingleAsync(ct);

        var ledger = await db.LedgerEntries
            .AsNoTracking()
            .Where(l => l.PaymentId == exception.PaymentId)
            .OrderBy(l => l.CreatedAt)
            .Select(l => new LedgerEntrySnapshot(l.EntryId, l.Type, l.Amount, l.Currency, l.CreatedAt))
            .ToListAsync(ct);

        return new ExceptionSnapshot(
            exception.ExceptionId,
            exception.PaymentId,
            exception.RuleCode,
            exception.Severity,
            exception.Status,
            exception.Message,
            exception.RaisedAt,
            new PaymentSnapshot(
                payment.EndToEndId,
                payment.DebtorIban,
                payment.CreditorIban,
                payment.Amount,
                payment.Currency,
                payment.ValueDate,
                payment.Status,
                clientId),
            ledger);
    }
}
