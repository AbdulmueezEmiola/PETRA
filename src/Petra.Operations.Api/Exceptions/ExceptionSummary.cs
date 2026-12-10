namespace Petra.Operations.Api.Exceptions;

public sealed record ExceptionSummary(
    Guid ExceptionId,
    Guid PaymentId,
    string RuleCode,
    string Severity,
    string Status,
    string EndToEndId,
    string CreditorIbanMasked,
    DateTimeOffset RaisedAt);

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int Total);