namespace Petra.Operations.Api.Exceptions;

public interface IExceptionQueryService
{
    Task<PagedResult<ExceptionSummary>> ListAsync(
        string? status,
        string? severity,
        int page,
        int pageSize,
        CancellationToken ct);
}