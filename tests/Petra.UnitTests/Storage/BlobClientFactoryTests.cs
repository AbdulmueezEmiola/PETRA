using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Petra.Infrastructure.Storage;

namespace Petra.UnitTests.Storage;

public class BlobClientFactoryTests
{
    private const string ServiceUri = "https://petra.blob.core.windows.net/";
    // "a2V5" is just base64 for "key".
    private const string ConnectionString =
        "DefaultEndpointsProtocol=https;AccountName=keyed;AccountKey=a2V5;EndpointSuffix=core.windows.net";

    [Theory]
    [InlineData(null)]
    [InlineData(ServiceUri)]
    public void Connection_string_wins(string? serviceUri)
    {
        var client = BlobClientFactory.Create(Settings(ConnectionString, serviceUri), Env(Environments.Production));

        Assert.Equal("keyed", client.AccountName);
        // Only a client holding an account key can sign SAS URIs.
        Assert.True(client.CanGenerateAccountSasUri);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public void Service_uri_without_a_key_uses_the_app_identity(string environment)
    {
        var client = BlobClientFactory.Create(Settings("", ServiceUri), Env(environment));

        Assert.Equal(new Uri(ServiceUri), client.Uri);
        Assert.False(client.CanGenerateAccountSasUri);
    }

    [Fact]
    public void Nothing_configured_uses_Azurite_in_Development()
    {
        var client = BlobClientFactory.Create(Settings(null, null), Env(Environments.Development));

        Assert.Equal("devstoreaccount1", client.AccountName);
    }

    [Fact]
    public void Nothing_configured_fails_outside_Development()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => BlobClientFactory.Create(Settings(null, null), Env(Environments.Production)));

        Assert.Contains("BlobStorage:ServiceUri", ex.Message);
        Assert.Contains("BlobStorage:ConnectionString", ex.Message);
    }

    private static HostingEnvironment Env(string name) => new() { EnvironmentName = name };

    private static IConfiguration Settings(string? connectionString, string? serviceUri) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["BlobStorage:ConnectionString"] = connectionString,
            ["BlobStorage:ServiceUri"] = serviceUri,
        }).Build();
}
