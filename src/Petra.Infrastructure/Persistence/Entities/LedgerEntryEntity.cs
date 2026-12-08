namespace Petra.Infrastructure.Persistence.Entities;

public sealed class LedgerEntryEntity
{
    public Guid EntryId { get; set; }
    public Guid PaymentId { get; set; }
    public string Type { get; set; } = default!;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = default!;
    public DateTimeOffset CreatedAt { get; set; }
}