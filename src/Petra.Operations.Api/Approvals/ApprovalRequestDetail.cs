namespace Petra.Operations.Api.Approvals;

public sealed record ApprovalRequestDetail(
    Guid ApprovalRequestId,
    Guid ExceptionId,
    Guid PaymentId,
    string Status,
    string RequestedBy,
    DateTimeOffset RequestedAt,
    string? DecidedBy,
    DateTimeOffset? DecidedAt,
    string? Reason);
