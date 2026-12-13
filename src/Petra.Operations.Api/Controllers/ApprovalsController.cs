using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Petra.Operations.Api.Approvals;
using Petra.Operations.Api.Auth;

namespace Petra.Operations.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/approvals")]
public sealed class ApprovalsController : ControllerBase
{
    [HttpPost("{id:guid}/decision")]
    [Authorize(Roles = DevAuthConstants.ApproverRole)]
    public async Task<IActionResult> Decide(
        Guid id,
        [FromBody] ApprovalDecisionRequest body,
        [FromServices] IApprovalService approvals,
        CancellationToken ct)
    {
        if (!Request.Headers.TryGetValue("Idempotency-Key", out var key) || string.IsNullOrWhiteSpace(key))
        {
            return Problem(statusCode: 400, title: "Missing Idempotency-Key header");
        }

        if (body.Decision is not ("Approve" or "Reject"))
        {
            return Problem(statusCode: 400, title: "Invalid decision",
                detail: "decision must be 'Approve' or 'Reject'.");
        }

        var result = await approvals.DecideAsync(
            id, body.Decision, body.Reason, User.Identity!.Name!, key.ToString()!, ct);

        return result.Outcome switch
        {
            ApprovalDecisionOutcome.NotFound => NotFound(),
            ApprovalDecisionOutcome.SelfApproval =>
                Problem(statusCode: 403, title: "Self-approval is not allowed",
                    detail: "The approver cannot be the same user who requested the approval."),
            ApprovalDecisionOutcome.AlreadyDecided =>
                Problem(statusCode: 409, title: "Already decided", detail: result.Detail),
            ApprovalDecisionOutcome.ConcurrentConflict =>
                Problem(statusCode: 409, title: "Concurrent decision",
                    detail: "This approval request was modified by another request; reload and retry."),
            _ => Ok(result.Request),
        };
    }
}

public sealed record ApprovalDecisionRequest(string Decision, string? Reason);
