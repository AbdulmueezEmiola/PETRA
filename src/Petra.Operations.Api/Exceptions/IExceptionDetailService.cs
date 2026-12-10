namespace Petra.Operations.Api.Exceptions;

public interface IExceptionDetailService
{
    Task<ExceptionDetail?> GetAsync(Guid exceptionId, CancellationToken ct);
}