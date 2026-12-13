namespace Petra.Infrastructure.Persistence.Entities;

public sealed class ApprovalRequestEntity
{
    public Guid ApprovalRequestId { get; set; }
    public Guid ExceptionId { get; set; }
    public Guid PaymentId { get; set; }
    public string RequestedBy { get; set; } = default!;
    public DateTimeOffset RequestedAt { get; set; }
    public string Status { get; set; } = default!;
    public string? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? Reason { get; set; }
    public string? IdempotencyKey { get; set; }
    public byte[] RowVersion { get; set; } = default!;
}
