using Azure.Storage.Blobs;
using Microsoft.Extensions.Options;
using Petra.Infrastructure.Storage;
using Petra.IntegrationTests.Fixtures;
using Testcontainers.Azurite;
using Xunit;

namespace Petra.IntegrationTests.Storage;

[Collection(AzuriteCollection.Name)]
public sealed class BlobFileStoreTests(AzuriteContainerFixture fx)
{
    private const string Sha256 = "AB1234567890ABCDEF1234567890ABCDEF1234567890ABCDEF1234567890AB";

    [Fact]
    public void PathFor_shards_by_the_first_two_hash_characters()
    {
        Assert.Equal("AB/" + Sha256, BlobFileStore.PathFor(Sha256));
    }

    [Fact]
    public void GetUri_composes_the_uri_without_any_network_call()
    {
        var store = new BlobFileStore(
            new BlobServiceClient(AzuriteConnectionString(fx.Azurite)),
            Options.Create(new BlobStorageOptions { ContainerName = "payment-files" }));

        var uri = store.GetUri(BlobFileStore.PathFor(Sha256));

        Assert.Contains($"payment-files/AB/{Sha256}", uri);
    }

    [Fact]
    public async Task Upload_then_upload_of_identical_content_is_a_harmless_overwrite()
    {
        var store = new BlobFileStore(
            new BlobServiceClient(AzuriteConnectionString(fx.Azurite)),
            Options.Create(new BlobStorageOptions { ContainerName = "payment-files" }));
        var blobPath = BlobFileStore.PathFor(Sha256);

        using var first = new MemoryStream("<test/>"u8.ToArray());
        await store.UploadAsync(blobPath, first, CancellationToken.None);

        using var second = new MemoryStream("<test/>"u8.ToArray());
        await store.UploadAsync(blobPath, second, CancellationToken.None);

        var blob = new BlobServiceClient(AzuriteConnectionString(fx.Azurite))
            .GetBlobContainerClient("payment-files")
            .GetBlobClient(blobPath);
        var download = await blob.DownloadContentAsync();
        Assert.Equal("<test/>", download.Value.Content.ToString());
    }

    private static string AzuriteConnectionString(AzuriteContainer azurite) =>
        "DefaultEndpointsProtocol=http;" +
        "AccountName=devstoreaccount1;" +
        "AccountKey=Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==;" +
        $"BlobEndpoint={azurite.GetBlobEndpoint()};";
}