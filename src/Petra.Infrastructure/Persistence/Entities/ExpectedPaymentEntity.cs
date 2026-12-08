namespace Petra.Infrastructure.Persistence.Entities;

public sealed class ExpectedPaymentEntity
{
    public Guid Id { get; set; }
    public string ClientId { get; set; } = default!;
    public string EndToEndId { get; set; } = default!;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = default!;
}