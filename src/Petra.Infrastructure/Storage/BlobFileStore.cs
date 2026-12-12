using Azure.Storage.Blobs;
using Microsoft.Extensions.Options;

namespace Petra.Infrastructure.Storage;

public sealed class BlobFileStore(
    BlobServiceClient client,
    IOptions<BlobStorageOptions> options) : IFileStore
{
    private readonly string _containerName = options.Value.ContainerName;

    public static string PathFor(string sha256) => $"{sha256[..2]}/{sha256}";

    public string GetUri(string blobPath) =>
        client.GetBlobContainerClient(_containerName).GetBlobClient(blobPath).Uri.ToString();

    public async Task UploadAsync(string blobPath, Stream content, CancellationToken ct)
    {
        var container = client.GetBlobContainerClient(_containerName);
        await container.CreateIfNotExistsAsync(cancellationToken: ct);
        var blob = container.GetBlobClient(blobPath);
        await blob.UploadAsync(content, overwrite: true, cancellationToken: ct);
    }
}