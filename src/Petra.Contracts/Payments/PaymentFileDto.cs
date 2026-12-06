namespace Petra.Contracts.Payments;

public sealed record PaymentFileDto(
    string FileId,
    string ClientId,
    IReadOnlyList<PaymentDto> Payments);