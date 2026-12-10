using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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
        [FromQuery] int page = 0,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var result = await service.ListAsync(status, severity, page, pageSize, ct);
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
}