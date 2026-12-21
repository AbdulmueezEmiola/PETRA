namespace Petra.Mcp.Reconciliation;

public sealed record ExpectedPaymentMatch(
    Guid Id,
    string EndToEndId,
    string ClientId,
    decimal Amount,
    string Currency,
    bool AmountMismatch,
    bool CurrencyMismatch,
    bool ClientMismatch);

public sealed record ExpectedPaymentNearMatch(
    Guid Id,
    string EndToEndId,
    string ClientId,
    decimal Amount,
    string Currency,
    string Reason,
    double Similarity);

public sealed record ExpectedPaymentMatchResult(
    ExpectedPaymentMatch? ExactMatch,
    IReadOnlyList<ExpectedPaymentNearMatch> NearMatches);
