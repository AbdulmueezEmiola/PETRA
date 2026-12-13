namespace Petra.Contracts.Events;

public sealed record ExceptionResolved(
    Guid ExceptionId,
    string Decision,
    string DecidedBy,
    string? Reason);