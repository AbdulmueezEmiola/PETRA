namespace Petra.Infrastructure.Persistence.Entities;

public sealed class OutboxEntity
{
    public Guid EventId { get; set; }
    public long Sequence { get; set; }
    public string Topic { get; set; } = default!;
    public string Key { get; set; } = default!;
    public string Payload { get; set; } = default!;
    public string? TraceContext { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
}