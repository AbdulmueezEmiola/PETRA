namespace Petra.Mcp.Reconciliation;

/// <summary>
/// Normalized Levenshtein similarity (1.0 = identical, 0.0 = completely
/// different) used to flag a likely data-entry typo in EndToEndId, not to
/// draw any conclusion stronger than "worth showing a human as a candidate".
/// </summary>
public static class EndToEndIdSimilarity
{
    public static double Score(string a, string b)
    {
        if (a == b) return 1.0;
        var maxLen = Math.Max(a.Length, b.Length);
        if (maxLen == 0) return 1.0;

        return 1.0 - (double)Distance(a, b) / maxLen;
    }

    private static int Distance(string a, string b)
    {
        var prev = new int[b.Length + 1];
        var curr = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) prev[j] = j;

        for (var i = 1; i <= a.Length; i++)
        {
            curr[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                curr[j] = Math.Min(Math.Min(curr[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }
            (prev, curr) = (curr, prev);
        }

        return prev[b.Length];
    }
}
