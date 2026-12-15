using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Petra.Operations.Api.Approvals;
using Petra.Operations.Api.Auth;
using Petra.Operations.Api.Exceptions;

namespace Petra.Operations.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/exceptions")]
public sealed class ExceptionsController() : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromServices] IExceptionQueryService service,
        [FromQuery] string? status,
        [FromQuery] string? severity,
        [FromQuery] Guid? fileId,
        [FromQuery] int page = 0,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var result = await service.ListAsync(status, severity, fileId, page, pageSize, ct);
        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(
        Guid id,
        [FromServices] IExceptionDetailService detailService,
        CancellationToken ct)
    {
        var detail = await detailService.GetAsync(id, ct);
        return detail is null ? NotFound() : Ok(detail);
    }

    [HttpGet("{id:guid}/timeline")]
    public async Task<IActionResult> Timeline(
        Guid id,
        [FromServices] IExceptionTimelineService timelineService,
        CancellationToken ct)
    {
        var events = await timelineService.ListAsync(id, ct);
        return events is null ? NotFound() : Ok(events);
    }

    [HttpPost("{id:guid}/approval-requests")]
    [Authorize(Roles = DevAuthConstants.OperatorRole)]
    public async Task<IActionResult> CreateApprovalRequest(
        Guid id,
        [FromServices] IApprovalService approvals,
        CancellationToken ct)
    {
        var result = await approvals.CreateRequestAsync(id, User.Identity!.Name!, ct);

        return result.Outcome switch
        {
            ApprovalRequestOutcome.ExceptionNotFound => NotFound(),
            ApprovalRequestOutcome.NotAwaitingTriage =>
                Problem(statusCode: 409, title: "Payment is not awaiting triage", detail: result.Detail),
            ApprovalRequestOutcome.AlreadyRequested =>
                Problem(statusCode: 409, title: "Approval request already exists", detail: result.Detail),
            _ => Created($"/api/approvals/{result.Request!.ApprovalRequestId}", result.Request),
        };
    }

    [HttpGet("{id:guid}/approval-request")]
    public async Task<IActionResult> GetApprovalRequest(
        Guid id,
        [FromServices] IApprovalService approvals,
        CancellationToken ct)
    {
        var request = await approvals.GetByExceptionAsync(id, ct);
        return request is null ? NotFound() : Ok(request);
    }
}