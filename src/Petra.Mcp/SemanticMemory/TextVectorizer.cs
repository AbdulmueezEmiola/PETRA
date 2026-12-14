using System.Text.RegularExpressions;

namespace Petra.Mcp.SemanticMemory;

/// <summary>
/// Minimal TF-IDF over a small in-memory document set, used to rank resolved
/// exceptions by textual similarity to the one being triaged. No external
/// embedding model or API key required — see CLAUDE.md Sprint 5 notes for why
/// this is a deliberate v1 choice, swappable later for a managed embedding
/// service the same way Redis/Kafka/Blob already swap local-vs-Azure.
/// </summary>
public static partial class TextVectorizer
{
    [GeneratedRegex(@"[a-z0-9]+")]
    private static partial Regex TokenPattern();

    public static IReadOnlyList<string> Tokenize(string text) =>
        TokenPattern().Matches(text.ToLowerInvariant())
            .Select(m => m.Value)
            .ToArray();

    /// <summary>
    /// Builds a TF-IDF vector per document (by index) over the shared vocabulary of `documents`.
    /// </summary>
    public static IReadOnlyList<IReadOnlyDictionary<string, double>> VectorizeCorpus(
        IReadOnlyList<IReadOnlyList<string>> documents)
    {
        var docCount = documents.Count;
        var documentFrequency = new Dictionary<string, int>();
        foreach (var tokens in documents)
        {
            foreach (var term in tokens.Distinct())
            {
                documentFrequency[term] = documentFrequency.GetValueOrDefault(term) + 1;
            }
        }

        var vectors = new List<IReadOnlyDictionary<string, double>>(docCount);
        foreach (var tokens in documents)
        {
            var termFrequency = new Dictionary<string, int>();
            foreach (var term in tokens)
            {
                termFrequency[term] = termFrequency.GetValueOrDefault(term) + 1;
            }

            var vector = new Dictionary<string, double>();
            foreach (var (term, tf) in termFrequency)
            {
                var idf = Math.Log((double)(docCount + 1) / (documentFrequency[term] + 1)) + 1.0;
                vector[term] = tf * idf;
            }
            vectors.Add(vector);
        }
        return vectors;
    }

    public static double CosineSimilarity(
        IReadOnlyDictionary<string, double> a, IReadOnlyDictionary<string, double> b)
    {
        double dot = 0, normA = 0, normB = 0;
        foreach (var (term, weight) in a)
        {
            normA += weight * weight;
            if (b.TryGetValue(term, out var otherWeight))
            {
                dot += weight * otherWeight;
            }
        }
        foreach (var weight in b.Values)
        {
            normB += weight * weight;
        }

        if (normA == 0 || normB == 0) return 0;
        return dot / (Math.Sqrt(normA) * Math.Sqrt(normB));
    }
}
