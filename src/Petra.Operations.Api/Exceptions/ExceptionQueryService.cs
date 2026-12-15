using Microsoft.EntityFrameworkCore;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Queue;

namespace Petra.Operations.Api.Exceptions;

public sealed class ExceptionQueryService(
    PetraDbContext db,
    IExceptionQueue queue) : IExceptionQueryService
{
    public async Task<PagedResult<ExceptionSummary>> ListAsync(
        string? status,
        string? severity,
        Guid? fileId,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        page = Math.Max(page, 0);

        // Fast path: no filters, first page — read the Redis ranking.
        if (status is null && severity is null && fileId is null && page == 0)
        {
            var entries = await queue.ListAsync(0, pageSize, ct);
            if (entries.Count > 0)
            {
                var totalValue = await queue.CountAsync(ct);
                var items = entries.Select(e => new ExceptionSummary(
                    e.ExceptionId, e.PaymentId, e.RuleCode, e.Severity,
                    Status: "Open", e.EndToEndId, e.CreditorIbanMasked, e.RaisedAt)).ToList();
                return new PagedResult<ExceptionSummary>(items, page, pageSize, totalValue);
            }
            // Redis is empty — fall through to SQL (the rebuild path).
        }
        // Filtered/paged path: SQL with WHERE, ORDER BY, OFFSET/FETCH.
        var query = db.Set<Petra.Infrastructure.Persistence.Entities.ExceptionEntity>()
            .AsNoTracking()
            .Where(e => status == null || e.Status == status)
            .Where(e => severity == null || e.Severity == severity)
            .Where(e => fileId == null || db.Payments.Any(p => p.PaymentId == e.PaymentId && p.FileId == fileId));

        var total = await query.CountAsync(ct);

        var rows = await query
            .OrderByDescending(e => e.Severity)   // "High" > "Medium" lexically? see note
            .ThenBy(e => e.RaisedAt)
            .Skip(page * pageSize)
            .Take(pageSize)
            .Join(db.Payments.AsNoTracking(),
                e => e.PaymentId, p => p.PaymentId,
                (e, p) => new { e, p })
            .Select(x => new ExceptionSummary(
                x.e.ExceptionId, x.e.PaymentId, x.e.RuleCode, x.e.Severity, x.e.Status,
                x.p.EndToEndId, MaskIban(x.p.CreditorIban), x.e.RaisedAt))
            .ToListAsync(ct);

        return new PagedResult<ExceptionSummary>(rows, page, pageSize, total);
    }

    private static string MaskIban(string iban) =>
        iban.Length <= 8 ? "****" : iban[..4] + new string('*', iban.Length - 8) + iban[^4..];
}