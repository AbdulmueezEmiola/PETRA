namespace Petra.Operations.Api.Approvals;

public enum ApprovalDecisionOutcome
{
    Decided,
    Replayed,
    NotFound,
    AlreadyDecided,
    SelfApproval,
    ConcurrentConflict,
}

public sealed record ApprovalDecided(
    Guid ApprovalRequestId,
    Guid ExceptionId,
    string Status,
    string? DecidedBy,
    DateTimeOffset? DecidedAt);

public sealed record DecideApprovalResult(
    ApprovalDecisionOutcome Outcome,
    ApprovalDecided? Request = null,
    string? Detail = null);
