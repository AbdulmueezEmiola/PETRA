namespace Petra.Contracts.Payments;

public sealed record PaymentDto(
    string EndToEndId,
    string DebtorIban,
    string CreditorIban,
    decimal Amount,
    string Currency,
    DateOnly ValueDate);