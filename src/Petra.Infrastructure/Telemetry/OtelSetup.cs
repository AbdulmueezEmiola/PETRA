using Azure.Monitor.OpenTelemetry.Exporter;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Petra.Contracts.Telemetry;

namespace Petra.Infrastructure.Telemetry;

public static class OtelSetup
{
    private const string LocalOtlpEndpoint = "http://localhost:4318";

    public static IServiceCollection AddPetraTelemetry(
        this IServiceCollection services, IConfiguration config, string serviceName)
    {
        var (otlpEndpoint, appInsights) = Destinations(config);

        services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(serviceName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource(PetraActivitySource.Instance.Name)
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation();

                if (otlpEndpoint is not null)
                {
                    tracing.AddOtlpExporter(o =>
                    {
                        o.Protocol = OtlpExportProtocol.HttpProtobuf;
                        o.Endpoint = new Uri($"{otlpEndpoint.TrimEnd('/')}/v1/traces");
                    });
                }

                if (appInsights is not null)
                {
                    tracing.AddAzureMonitorTraceExporter(o =>
                    {
                        o.ConnectionString = appInsights;
                        // Keep every trace. The exporter otherwise limits traces per
                        // second, and one missing span breaks the end-to-end trace.
                        o.TracesPerSecond = null;
                        o.SamplingRatio = 1.0F;
                        // Not supported by the trace-only exporter, which warns if it's on.
                        o.EnableLiveMetrics = false;
                    });
                }
            });

        return services;
    }

    /// <summary>
    /// Application Insights when its connection string is set, OTLP when an endpoint
    /// is set, both when both are, and the local Jaeger when neither is.
    /// </summary>
    internal static (string? OtlpEndpoint, string? AppInsights) Destinations(IConfiguration config)
    {
        var appInsights = Value("APPLICATIONINSIGHTS_CONNECTION_STRING");
        var otlpEndpoint = Value("Otel:Endpoint") ?? Value("OTEL_EXPORTER_OTLP_ENDPOINT");

        return (otlpEndpoint ?? (appInsights is null ? LocalOtlpEndpoint : null), appInsights);

        string? Value(string key) => config[key] is { Length: > 0 } value ? value : null;
    }
}
