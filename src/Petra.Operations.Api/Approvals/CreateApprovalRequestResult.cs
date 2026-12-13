namespace Petra.Operations.Api.Approvals;

public enum ApprovalRequestOutcome
{
    Created,
    ExceptionNotFound,
    NotAwaitingTriage,
    AlreadyRequested,
}

public sealed record ApprovalRequestCreated(
    Guid ApprovalRequestId,
    Guid ExceptionId,
    Guid PaymentId,
    string Status,
    string RequestedBy,
    DateTimeOffset RequestedAt);

public sealed record CreateApprovalRequestResult(
    ApprovalRequestOutcome Outcome,
    ApprovalRequestCreated? Request = null,
    string? Detail = null);
