using Microsoft.EntityFrameworkCore;
using Petra.Infrastructure.Persistence;

namespace Petra.Mcp.Reconciliation;

public sealed class McpReconciliationReader(PetraDbContext db)
{
    // A small, flat amount tolerance (not a percentage) - enough to catch a
    // rounding difference, not enough to paper over a materially wrong amount.
    private const decimal AmountTolerance = 1.00m;

    // Below this normalized similarity, two EndToEndIds are treated as
    // unrelated rather than a likely typo of each other. This project's
    // EndToEndIds are fixed-width ("INV-NNNN"), so any two same-length ids
    // are already ~0.75 similar by sharing the prefix; 0.8 is chosen so a
    // genuine single-character typo (0.875 for an 8-char id) passes while
    // two-or-more-character differences (0.75) do not.
    private const double SimilarityThreshold = 0.8;

    public async Task<ExpectedPaymentMatchResult> FindMatchesAsync(
        string endToEndId, string clientId, string currency, decimal amount, CancellationToken ct)
    {
        var all = await db.ExpectedPayments.AsNoTracking().ToListAsync(ct);

        var exact = all.FirstOrDefault(e => e.EndToEndId == endToEndId);
        var exactMatch = exact is null
            ? null
            : new ExpectedPaymentMatch(
                exact.Id,
                exact.EndToEndId,
                exact.ClientId,
                exact.Amount,
                exact.Currency,
                AmountMismatch: exact.Amount != amount,
                CurrencyMismatch: !string.Equals(exact.Currency, currency, StringComparison.OrdinalIgnoreCase),
                ClientMismatch: !string.Equals(exact.ClientId, clientId, StringComparison.OrdinalIgnoreCase));

        if (exactMatch is not null)
        {
            return new ExpectedPaymentMatchResult(exactMatch, []);
        }

        var nearMatches = new List<ExpectedPaymentNearMatch>();
        foreach (var candidate in all)
        {
            var sameClientCurrencyWithinTolerance =
                string.Equals(candidate.ClientId, clientId, StringComparison.OrdinalIgnoreCase)
                && string.Equals(candidate.Currency, currency, StringComparison.OrdinalIgnoreCase)
                && Math.Abs(candidate.Amount - amount) <= AmountTolerance;

            var similarity = EndToEndIdSimilarity.Score(candidate.EndToEndId, endToEndId);
            var similarEndToEndId = similarity >= SimilarityThreshold;

            if (!sameClientCurrencyWithinTolerance && !similarEndToEndId)
            {
                continue;
            }

            var reason = (sameClientCurrencyWithinTolerance, similarEndToEndId) switch
            {
                (true, true) => "AmountToleranceAndSimilarEndToEndId",
                (true, false) => "AmountTolerance",
                _ => "SimilarEndToEndId",
            };

            nearMatches.Add(new ExpectedPaymentNearMatch(
                candidate.Id, candidate.EndToEndId, candidate.ClientId, candidate.Amount, candidate.Currency,
                reason, similarity));
        }

        var ranked = nearMatches
            .OrderByDescending(n => n.Similarity)
            .Take(5)
            .ToList();

        return new ExpectedPaymentMatchResult(null, ranked);
    }
}
