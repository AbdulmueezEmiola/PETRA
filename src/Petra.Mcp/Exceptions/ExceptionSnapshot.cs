namespace Petra.Mcp.Exceptions;

public sealed record ExceptionSnapshot(
    Guid ExceptionId,
    Guid PaymentId,
    string RuleCode,
    string Severity,
    string Status,
    string Message,
    DateTimeOffset RaisedAt,
    PaymentSnapshot Payment,
    IReadOnlyList<LedgerEntrySnapshot> Ledger);

public sealed record PaymentSnapshot(
    string EndToEndId,
    string DebtorIban,
    string CreditorIban,
    decimal Amount,
    string Currency,
    DateOnly ValueDate,
    string Status,
    string ClientId);

public sealed record LedgerEntrySnapshot(
    Guid EntryId,
    string Type,
    decimal Amount,
    string Currency,
    DateTimeOffset CreatedAt);
