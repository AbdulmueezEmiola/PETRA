namespace Petra.Infrastructure.Audit;

public interface IAuditStore
{
    Task UpsertAsync(AuditEventDocument doc, CancellationToken ct);
    Task<AuditEventDocument?> GetAsync(Guid eventId, Guid paymentId, CancellationToken ct);
}