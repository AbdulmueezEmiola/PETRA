namespace Petra.Infrastructure.CoreBanking;

public sealed record CoreBankingPostRequest(
    Guid PaymentId,
    string EndToEndId,
    decimal Amount,
    string Currency,
    Guid IdempotencyKey);

public sealed record CoreBankingPostResponse(bool Posted, DateTimeOffset PostedAt);

public interface ICoreBankingClient
{
    Task<CoreBankingPostResponse> PostAsync(CoreBankingPostRequest request, CancellationToken ct);
}