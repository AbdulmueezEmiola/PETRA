using Petra.Infrastructure.Queue;
using Xunit;

namespace Petra.UnitTests.Queue;

public sealed class ScoreTests
{
    [Fact]
    public void High_older_sorts_before_high_newer()
    {
        var older = Entry("High", "2026-12-01T00:00:00Z");
        var newer = Entry("High", "2026-12-06T00:00:00Z");
        Assert.True(Score.For(older) > Score.For(newer));
    }

    [Fact]
    public void Any_high_sorts_before_any_medium()
    {
        var high = Entry("High", "2026-12-06T00:00:00Z");
        var medium = Entry("Medium", "2026-12-01T00:00:00Z");
        Assert.True(Score.For(high) > Score.For(medium));
    }

    [Fact]
    public void Same_severity_same_time_same_score()
    {
        var t = DateTimeOffset.Parse("2026-12-06T00:00:00Z");
        Assert.Equal(Score.For(Entry("High", t)), Score.For(Entry("High", t)));
    }

    private static OpenExceptionEntry Entry(string severity, string raisedAt) =>
    new(
        ExceptionId: Guid.NewGuid(),
        PaymentId: Guid.NewGuid(),
        RuleCode: "R",
        Severity: severity,
        EndToEndId: "INV-1",
        CreditorIbanMasked: "DE89************3000",
        RaisedAt: DateTimeOffset.Parse(raisedAt));

    private static OpenExceptionEntry Entry(string severity, DateTimeOffset t) =>
        new(
            ExceptionId: Guid.NewGuid(),
            PaymentId: Guid.NewGuid(),
            RuleCode: "R",
            Severity: severity,
            EndToEndId: "INV-1",
            CreditorIbanMasked: "DE89************3000",
            RaisedAt: t);
}