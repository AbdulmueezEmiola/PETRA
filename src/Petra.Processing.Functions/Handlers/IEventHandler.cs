using Petra.Contracts.Events;

namespace Petra.Processing.Functions.Handlers;

public interface IEventHandler<TData>
{
    Task<HandleResult> HandleAsync(EventEnvelope<TData> envelope, CancellationToken ct);
}

public enum HandleResult { Cleared, Exceptional, Skipped, Orphan }