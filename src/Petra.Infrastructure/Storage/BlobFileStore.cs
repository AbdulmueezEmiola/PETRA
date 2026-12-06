using Azure.Storage.Blobs;
using Microsoft.Extensions.Options;

namespace Petra.Infrastructure.Storage;

public sealed class BlobFileStore(
    BlobServiceClient client,
    IOptions<BlobStorageOptions> options) : IFileStore
{
    private readonly string _containerName = options.Value.ContainerName;

    public async Task<string> UploadAsync(string clientId, string fileId, Stream content, CancellationToken ct)
    {
        var container = client.GetBlobContainerClient(_containerName);
        await container.CreateIfNotExistsAsync(cancellationToken: ct);
        var blob = container.GetBlobClient($"{clientId}/{fileId}");
        await blob.UploadAsync(content, overwrite: true, cancellationToken: ct);
        return blob.Uri.ToString();
    }
}