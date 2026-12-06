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
    [Fact]
    public async Task Upload_returns_uri_with_client_and_file()
    {
        var store = new BlobFileStore(
            new BlobServiceClient(AzuriteConnectionString(fx.Azurite)),
            Options.Create(new BlobStorageOptions { ContainerName = "payment-files" }));

        using var content = new MemoryStream("<test/>"u8.ToArray());
        var uri = await store.UploadAsync("ACME", "F-0001", content, CancellationToken.None);

        Assert.Contains("payment-files/ACME/F-0001", uri);
    }

    private static string AzuriteConnectionString(AzuriteContainer azurite) =>
        "DefaultEndpointsProtocol=http;" +
        "AccountName=devstoreaccount1;" +
        "AccountKey=Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==;" +
        $"BlobEndpoint={azurite.GetBlobEndpoint()};";
}