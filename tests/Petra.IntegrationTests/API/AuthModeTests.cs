extern alias OperationsApiAssembly;
using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Petra.IntegrationTests.Api;

/// <summary>
/// How the Operations API starts for each Auth:Mode. Needs no containers: nothing
/// here gets as far as a database. The rules themselves are in DevAuthTests and
/// ApprovalsTests.
/// </summary>
public sealed class AuthModeTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("EntraId")]
    [InlineData("devheader")]
    public void Missing_or_unknown_mode_stops_startup(string? mode)
    {
        using var factory = Factory(Environments.Production, mode);

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("Auth:Mode", ex.ToString());
        Assert.Contains("Valid values: DevHeader", ex.ToString());
    }

    [Fact]
    public async Task Header_mode_in_Production_authenticates_and_warns()
    {
        var logs = new CollectingLoggerProvider();
        await using var factory = Factory(Environments.Production, "DevHeader", logs);

        await AssertHeaderModeIsActiveAsync(factory, logs);
    }

    [Fact]
    public async Task Development_uses_header_mode_with_no_extra_setup()
    {
        var logs = new CollectingLoggerProvider();
        await using var factory = Factory(Environments.Development, mode: null, logs);

        await AssertHeaderModeIsActiveAsync(factory, logs);
    }

    private static async Task AssertHeaderModeIsActiveAsync(
        WebApplicationFactory<OperationsApiAssembly.Program> factory, CollectingLoggerProvider logs)
    {
        using var client = factory.CreateClient();

        // With no scheme registered this would be a server error, not a 401.
        var response = await client.GetAsync("/api/exceptions");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(logs.Warnings, w => w.Contains("identities are NOT verified"));
    }

    private static WebApplicationFactory<OperationsApiAssembly.Program> Factory(
        string environment, string? mode, ILoggerProvider? logs = null) =>
        new WebApplicationFactory<OperationsApiAssembly.Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("ConnectionStrings:Petra", "Server=unused;Database=unused");
            builder.UseSetting("Cosmos:Endpoint", "https://unused.example/");
            if (mode is not null) builder.UseSetting("Auth:Mode", mode);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IHostedService>();
                if (logs is not null) services.AddSingleton(logs);
            });
        });

    private sealed class CollectingLoggerProvider : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Warnings { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;
        public void Dispose() { }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel)) Warnings.Enqueue(formatter(state, exception));
        }
    }
}
