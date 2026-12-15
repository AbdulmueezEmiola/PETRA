using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Petra.Contracts.Telemetry;

namespace Petra.Infrastructure.Telemetry;

public static class OtelSetup
{
    public static IServiceCollection AddPetraTelemetry(
        this IServiceCollection services, IConfiguration config, string serviceName)
    {
        var endpoint = config["Otel:Endpoint"]
            ?? Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT")
            ?? "http://localhost:4318";

        services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(serviceName))
            .WithTracing(tracing => tracing
                .AddSource(PetraActivitySource.Instance.Name)
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddOtlpExporter(o =>
                {
                    o.Protocol = OtlpExportProtocol.HttpProtobuf;
                    o.Endpoint = new Uri($"{endpoint.TrimEnd('/')}/v1/traces");
                }));

        return services;
    }
}
