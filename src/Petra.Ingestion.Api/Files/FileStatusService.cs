using Microsoft.EntityFrameworkCore;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Persistence.Entities;

namespace Petra.Ingestion.Api.Files;

public sealed class FileStatusService(PetraDbContext db) : IFileStatusService
{
    public async Task<FileStatus?> GetAsync(Guid fileId, CancellationToken ct)
    {
        var file = await db.PaymentFiles
            .AsNoTracking()
            .SingleOrDefaultAsync(f => f.FileId == fileId, ct);
        if (file is null) return null;

        var statuses = await db.Payments
            .AsNoTracking()
            .Where(p => p.FileId == fileId)
            .Select(p => p.Status)
            .ToListAsync(ct);

        var paymentCount = statuses.Count;
        var clearedCount = statuses.Count(s => s == "Cleared");
        var exceptionCount = statuses.Count(s => s == "Exception");
        var pendingCount = statuses.Count(s => s == "Received");

        var status = DeriveStatus(paymentCount, pendingCount);

        return new FileStatus(
            file.FileId,
            file.ExternalFileId,
            file.ClientId,
            file.ReceivedAt,
            paymentCount,
            clearedCount,
            exceptionCount,
            pendingCount,
            status,
            file.ArchivedAt is not null);
    }

    private static string DeriveStatus(int paymentCount, int pendingCount)
    {
        if (paymentCount == 0) return "Received";
        if (pendingCount == paymentCount) return "Received";
        if (pendingCount == 0) return "Complete";
        return "Processing";
    }
}