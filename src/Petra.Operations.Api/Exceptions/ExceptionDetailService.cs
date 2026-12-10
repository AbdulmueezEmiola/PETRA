using Microsoft.EntityFrameworkCore;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Persistence.Entities;

namespace Petra.Operations.Api.Exceptions;

public sealed class ExceptionDetailService(PetraDbContext db) : IExceptionDetailService
{
    public async Task<ExceptionDetail?> GetAsync(Guid exceptionId, CancellationToken ct)
    {
        var exception = await db.Set<ExceptionEntity>()
            .AsNoTracking()
            .SingleOrDefaultAsync(e => e.ExceptionId == exceptionId, ct);
        if (exception is null) return null;

        var payment = await db.Payments
            .AsNoTracking()
            .SingleAsync(p => p.PaymentId == exception.PaymentId, ct);

        var ledger = await db.Set<LedgerEntryEntity>()
            .AsNoTracking()
            .Where(l => l.PaymentId == exception.PaymentId)
            .OrderBy(l => l.CreatedAt)
            .Select(l => new LedgerEntryDetail(l.EntryId, l.Type, l.Amount, l.Currency, l.CreatedAt))
            .ToListAsync(ct);

        return new ExceptionDetail(
            exception.ExceptionId,
            exception.PaymentId,
            exception.RuleCode,
            exception.Severity,
            exception.Status,
            exception.Message,
            exception.RaisedAt,
            new PaymentDetail(
                payment.EndToEndId,
                payment.DebtorIban,
                payment.CreditorIban,
                payment.Amount,
                payment.Currency,
                payment.ValueDate,
                payment.Status),
            ledger,
            exception.RowVersion);
    }
}