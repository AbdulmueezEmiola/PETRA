namespace Petra.Domain.Payments;

public sealed class Payment
{
    public required Guid PaymentId { get; init; }
    public required string EndToEndId { get; init; }
    public required string DebtorIban { get; init; }
    public required string CreditorIban { get; init; }
    public required decimal Amount { get; init; }
    public required string Currency { get; init; }
    public required DateOnly ValueDate { get; init; }
    public PaymentStatus Status { get; set; } = PaymentStatus.Received;
}