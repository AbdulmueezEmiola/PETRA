namespace Petra.Infrastructure.Persistence.Entities;

public sealed class InboxEntity
{
    public string Consumer { get; set; } = default!;
    public Guid EventId { get; set; }
    public DateTimeOffset ProcessedAt { get; set; }
}