namespace Petra.Operations.Api.Exceptions;

public sealed record ExceptionDetail(
    Guid ExceptionId,
    Guid PaymentId,
    string RuleCode,
    string Severity,
    string Status,
    string Message,
    DateTimeOffset RaisedAt,
    PaymentDetail Payment,
    IReadOnlyList<LedgerEntryDetail> Ledger,
    byte[] RowVersion);

public sealed record PaymentDetail(
    string EndToEndId,
    string DebtorIban,
    string CreditorIban,
    decimal Amount,
    string Currency,
    DateOnly ValueDate,
    string Status);

public sealed record LedgerEntryDetail(
    Guid EntryId,
    string Type,
    decimal Amount,
    string Currency,
    DateTimeOffset CreatedAt);