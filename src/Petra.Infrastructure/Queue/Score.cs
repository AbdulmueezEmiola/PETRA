using Petra.Infrastructure.Queue;

public static class Score
{
    private const long SeverityBand = 10_000_000_000L; // 10^10

    public static double For(OpenExceptionEntry entry)
    {
        var severity = entry.Severity == "High" ? 2 : 1;
        var seconds = entry.RaisedAt.ToUnixTimeSeconds();
        return severity * SeverityBand - seconds;
    }
}