using Microsoft.EntityFrameworkCore;
using Petra.Processing.Functions.Retry;
using Xunit;

namespace Petra.UnitTests.Retry;

public sealed class RetryPolicyTests
{
    [Fact]
    public void InvalidOperation_is_permanent()
    {
        var policy = new RetryPolicy();
        Assert.True(policy.IsPermanent(new InvalidOperationException()));
    }

    [Fact]
    public void DbUpdateException_is_transient()
    {
        var policy = new RetryPolicy();
        Assert.True(policy.IsTransient(new DbUpdateException("test")));
    }

    [Fact]
    public void Unknown_is_neither_permanent_nor_transient()
    {
        var policy = new RetryPolicy();
        var ex = new NullReferenceException();
        Assert.False(policy.IsPermanent(ex));
        Assert.False(policy.IsTransient(ex));
    }

    [Fact]
    public void Delay_doubles_each_attempt()
    {
        var policy = new RetryPolicy(baseDelay: TimeSpan.FromSeconds(1));
        Assert.Equal(TimeSpan.FromSeconds(1), policy.DelayFor(1));
        Assert.Equal(TimeSpan.FromSeconds(2), policy.DelayFor(2));
        Assert.Equal(TimeSpan.FromSeconds(4), policy.DelayFor(3));
    }
}