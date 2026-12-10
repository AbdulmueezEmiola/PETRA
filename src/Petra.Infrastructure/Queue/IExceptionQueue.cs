namespace Petra.Infrastructure.Queue;

public sealed record OpenExceptionEntry(
    Guid ExceptionId,
    Guid PaymentId,
    string RuleCode,
    string Severity,
    string EndToEndId,
    string CreditorIbanMasked,
    DateTimeOffset RaisedAt);

public interface IExceptionQueue
{
    Task EnqueueAsync(OpenExceptionEntry entry, CancellationToken ct);
    Task RemoveAsync(Guid exceptionId, CancellationToken ct);
    Task<IReadOnlyList<OpenExceptionEntry>> ListAsync(int skip, int take, CancellationToken ct);
    Task<int> CountAsync(CancellationToken ct);

}