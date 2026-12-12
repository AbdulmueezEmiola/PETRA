namespace Petra.Infrastructure.Persistence.Entities;

public sealed class PaymentFileEntity
{
    public Guid FileId { get; set; }
    public string ClientId { get; set; } = default!;
    public string ExternalFileId { get; set; } = default!;
    public string BlobUri { get; set; } = default!;
    public string Sha256 { get; set; } = default!;
    public DateTimeOffset ReceivedAt { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
}