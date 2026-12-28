using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Petra.Infrastructure.Storage;

public static class BlobClientFactory
{
    /// <summary>
    /// A connection string wins; otherwise the service URI with the app's own
    /// Azure identity; otherwise Azurite, in Development only.
    /// </summary>
    public static BlobServiceClient Create(IConfiguration config, IHostEnvironment environment)
    {
        if (config["BlobStorage:ConnectionString"] is { Length: > 0 } connectionString)
            return new BlobServiceClient(connectionString);

        if (config["BlobStorage:ServiceUri"] is { Length: > 0 } serviceUri)
            return new BlobServiceClient(new Uri(serviceUri), new DefaultAzureCredential());

        if (environment.IsDevelopment())
            return new BlobServiceClient("UseDevelopmentStorage=true");

        throw new InvalidOperationException(
            "Blob Storage is not configured. Set BlobStorage:ServiceUri to use the app's " +
            "managed identity, or BlobStorage:ConnectionString to use a key.");
    }
}
