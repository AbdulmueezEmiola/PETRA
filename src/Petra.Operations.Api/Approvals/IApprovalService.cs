namespace Petra.Operations.Api.Approvals;

public interface IApprovalService
{
    Task<CreateApprovalRequestResult> CreateRequestAsync(
        Guid exceptionId, string requestedBy, CancellationToken ct);

    Task<DecideApprovalResult> DecideAsync(
        Guid approvalRequestId, string decision, string? reason,
        string decidedBy, string idempotencyKey, CancellationToken ct);

    Task<ApprovalRequestDetail?> GetByExceptionAsync(Guid exceptionId, CancellationToken ct);
}
