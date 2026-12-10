namespace Petra.Infrastructure.Queue;

public sealed class ExceptionQueueProjector(IExceptionQueue queue)
{
    public Task OnExceptionRaisedAsync(
    Guid exceptionId,
    Guid paymentId,
    string ruleCode,
    string severity,
    string endToEndId,
    string creditorIbanMasked,
    DateTimeOffset raisedAt,
    CancellationToken ct)
    {
        return queue.EnqueueAsync(
            new OpenExceptionEntry(
                exceptionId, paymentId, ruleCode, severity,
                endToEndId, creditorIbanMasked, raisedAt),
            ct);
    }

    public Task OnExceptionResolvedAsync(Guid exceptionId, CancellationToken ct)
    {
        return queue.RemoveAsync(exceptionId, ct);
    }
}