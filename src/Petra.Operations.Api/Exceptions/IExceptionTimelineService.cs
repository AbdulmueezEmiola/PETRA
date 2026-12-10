namespace Petra.Operations.Api.Exceptions;

public interface IExceptionTimelineService
{
    Task<IReadOnlyList<TimelineEvent>?> ListAsync(Guid exceptionId, CancellationToken ct);
}