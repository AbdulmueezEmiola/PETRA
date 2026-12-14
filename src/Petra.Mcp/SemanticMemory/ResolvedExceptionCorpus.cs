using Microsoft.EntityFrameworkCore;
using Petra.Infrastructure.Persistence;

namespace Petra.Mcp.SemanticMemory;

public sealed record ResolvedExceptionCase(
    Guid ExceptionId,
    Guid PaymentId,
    string RuleCode,
    string Message,
    string Decision,
    string? Reason,
    DateTimeOffset DecidedAt);

public sealed record SimilarCase(ResolvedExceptionCase Case, double Score);

public sealed class ResolvedExceptionCorpus(PetraDbContext db)
{
    public async Task<IReadOnlyList<SimilarCase>> FindSimilarAsync(
        Guid exceptionId, int topK, CancellationToken ct)
    {
        var query = await db.Exceptions
            .AsNoTracking()
            .Where(e => e.ExceptionId == exceptionId)
            .Select(e => new { e.RuleCode, e.Message })
            .SingleOrDefaultAsync(ct);
        if (query is null) return [];

        var resolvedCases = await db.Exceptions
            .AsNoTracking()
            .Where(e => e.Status == "Resolved" && e.ExceptionId != exceptionId)
            .Join(db.ApprovalRequests.AsNoTracking().Where(r => r.Status == "Approved" || r.Status == "Rejected"),
                e => e.ExceptionId, r => r.ExceptionId,
                (e, r) => new ResolvedExceptionCase(
                    e.ExceptionId, e.PaymentId, e.RuleCode, e.Message,
                    r.Status, r.Reason, r.DecidedAt!.Value))
            .ToListAsync(ct);

        if (resolvedCases.Count == 0) return [];

        var documents = resolvedCases
            .Select(c => TextVectorizer.Tokenize($"{c.RuleCode} {c.Message} {c.Reason}"))
            .Append(TextVectorizer.Tokenize($"{query.RuleCode} {query.Message}"))
            .ToList();

        var vectors = TextVectorizer.VectorizeCorpus(documents);
        var queryVector = vectors[^1];

        return resolvedCases
            .Select((c, i) => new SimilarCase(c, TextVectorizer.CosineSimilarity(queryVector, vectors[i])))
            .OrderByDescending(s => s.Score)
            .Take(topK)
            .ToList();
    }
}
