using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Trace;
using Petra.Contracts.Telemetry;
using Petra.Infrastructure.Telemetry;

namespace Petra.UnitTests.Telemetry;

public class OtelSetupTests
{
    private const string AppInsights = "InstrumentationKey=00000000-0000-0000-0000-000000000001";

    [Theory]
    // appInsights, Otel:Endpoint, OTEL_EXPORTER_OTLP_ENDPOINT -> OTLP, App Insights
    [InlineData(null, null, null, "http://localhost:4318", null)]
    [InlineData("", "", "", "http://localhost:4318", null)]
    [InlineData(null, "http://jaeger:4318", null, "http://jaeger:4318", null)]
    [InlineData(null, null, "http://env:4318", "http://env:4318", null)]
    [InlineData(null, "http://jaeger:4318", "http://env:4318", "http://jaeger:4318", null)]
    [InlineData(AppInsights, null, null, null, AppInsights)]
    [InlineData(AppInsights, "http://jaeger:4318", null, "http://jaeger:4318", AppInsights)]
    public void Destination_follows_the_settings(
        string? appInsights, string? endpoint, string? envEndpoint, string? expectedOtlp, string? expectedAppInsights)
    {
        var destinations = OtelSetup.Destinations(Settings(appInsights, endpoint, envEndpoint));

        Assert.Equal((expectedOtlp, expectedAppInsights), destinations);
    }

    [Fact]
    public void Every_trace_reaches_both_destinations_under_the_service_name()
    {
        using var otlp = new FakeCollector();
        using var azure = new FakeCollector();
        var services = new ServiceCollection().AddLogging().AddPetraTelemetry(
            Settings($"{AppInsights};IngestionEndpoint={azure.Url}", otlp.Url, null), "petra-test-service");
        using var provider = services.BuildServiceProvider();
        var tracer = provider.GetRequiredService<TracerProvider>();

        // Far more than the Azure exporter's default limit of a few traces per second.
        const int count = 100;
        for (var i = 0; i < count; i++)
        {
            using var activity = PetraActivitySource.Instance.StartActivity($"test-span-{i:D3}");
        }
        Assert.True(tracer.ForceFlush(15_000));

        foreach (var received in new[] { otlp.Received, azure.Received })
        {
            Assert.Contains("petra-test-service", received);
            Assert.All(Enumerable.Range(0, count), i => Assert.Contains($"test-span-{i:D3}", received));
        }
    }

    private static IConfiguration Settings(string? appInsights, string? endpoint, string? envEndpoint) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["APPLICATIONINSIGHTS_CONNECTION_STRING"] = appInsights,
            ["Otel:Endpoint"] = endpoint,
            ["OTEL_EXPORTER_OTLP_ENDPOINT"] = envEndpoint,
        }).Build();

    /// <summary>Accepts whatever an exporter posts and keeps it as text.</summary>
    private sealed class FakeCollector : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly ConcurrentQueue<string> _bodies = new();

        public FakeCollector()
        {
            using (var probe = new TcpListener(IPAddress.Loopback, 0))
            {
                probe.Start();
                Url = $"http://localhost:{((IPEndPoint)probe.LocalEndpoint).Port}/";
            }
            _listener.Prefixes.Add(Url);
            _listener.Start();
            _ = Task.Run(ServeAsync);
        }

        public string Url { get; }

        public string Received => string.Concat(_bodies);

        public void Dispose() => _listener.Close();

        private async Task ServeAsync()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try { context = await _listener.GetContextAsync(); }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }

                Stream body = context.Request.InputStream;
                if (context.Request.Headers["Content-Encoding"] == "gzip")
                    body = new GZipStream(body, CompressionMode.Decompress);
                using var reader = new StreamReader(body, Encoding.Latin1);
                var text = await reader.ReadToEndAsync();
                _bodies.Enqueue(text);

                if (context.Request.Url!.AbsolutePath.EndsWith("/track"))
                {
                    var items = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
                    context.Response.ContentType = "application/json";
                    context.Response.OutputStream.Write(Encoding.UTF8.GetBytes(
                        $$"""{"itemsReceived":{{items}},"itemsAccepted":{{items}},"errors":[]}"""));
                }
                context.Response.Close();
            }
        }
    }
}
