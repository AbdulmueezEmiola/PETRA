namespace Petra.Infrastructure.Persistence.Entities;

public sealed class PaymentEntity
{
    public Guid PaymentId { get; set; }
    public Guid FileId { get; set; }
    public int Seq { get; set; }
    public string EndToEndId { get; set; } = default!;
    public string DebtorIban { get; set; } = default!;
    public string CreditorIban { get; set; } = default!;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = default!;
    public DateOnly ValueDate { get; set; }
    public string Status { get; set; } = default!;
    public byte[] RowVersion { get; set; } = default!;
}