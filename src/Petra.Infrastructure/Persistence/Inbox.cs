using Microsoft.EntityFrameworkCore;
using Petra.Infrastructure.Persistence.Entities;

namespace Petra.Infrastructure.Persistence;

public sealed class Inbox(PetraDbContext db)
{
    public async Task<bool> TryClaimAsync(
        string consumer,
        Guid eventId,
        CancellationToken ct)
    {
        var entry = db.Inbox.Add(new InboxEntity
        {
            Consumer = consumer,
            EventId = eventId,
            ProcessedAt = DateTimeOffset.UtcNow,
        });

        try
        {
            // SaveChanges here does NOT commit — the caller owns the transaction.
            // If the insert violates the PK, EF throws DbUpdateException.
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // The event was already claimed. Detach the attempted entity so the
            // caller's transaction isn't poisoned by a failed insert.   
            entry.State = EntityState.Detached;
            return false;
        }
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2627 or 2601 };
}