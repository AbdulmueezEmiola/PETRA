using Azure.Identity;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Petra.Infrastructure.Audit;

public static class CosmosClientFactory
{
    /// <summary>A key wins; without one, the client uses the app's own Azure identity.</summary>
    public static CosmosClient Create(IConfiguration config, IHostEnvironment environment)
    {
        if (config["Cosmos:Endpoint"] is not { Length: > 0 } endpoint)
        {
            throw new InvalidOperationException(
                "Cosmos DB is not configured. Set Cosmos:Endpoint, and Cosmos:Key " +
                "unless the app should use its managed identity.");
        }

        var options = new CosmosClientOptions
        {
            ConnectionMode = Enum.Parse<ConnectionMode>(
                config["Cosmos:ConnectionMode"] ?? "Gateway", ignoreCase: true),
        };

        // The Cosmos emulator's self-signed cert isn't in any trust store inside a
        // container; this only ever gets turned on against that emulator, never a
        // real Cosmos account (which has a CA-signed cert). Gated on IsDevelopment()
        // too, not just the config flag - a stray "true" in a non-local config can't
        // disable cert validation unless the environment also claims to be Development.
        // Petra.Processing.Functions is a generic host, so its environment comes from
        // DOTNET_ENVIRONMENT, not ASPNETCORE_ENVIRONMENT.
        if (environment.IsDevelopment() && config.GetValue<bool>("Cosmos:AllowInvalidCert"))
        {
            options.HttpClientFactory = () => new HttpClient(new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = (_, _, _, _) => true,
            });
        }

        return config["Cosmos:Key"] is { Length: > 0 } key
            ? new CosmosClient(endpoint, key, options)
            : new CosmosClient(endpoint, new DefaultAzureCredential(), options);
    }
}
