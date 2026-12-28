using System.Reflection;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Petra.Infrastructure.Audit;

namespace Petra.UnitTests.Audit;

public class CosmosClientFactoryTests
{
    private const string Endpoint = "https://petra.documents.azure.com/";

    [Fact]
    public void Configured_key_is_used()
    {
        using var client = CosmosClientFactory.Create(Settings(Endpoint, key: "a2V5"), Env(Environments.Production));

        Assert.Equal(new Uri(Endpoint), client.Endpoint);
        Assert.Contains("MasterKey", CredentialType(client));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Endpoint_without_a_key_uses_the_app_identity(string? key)
    {
        using var client = CosmosClientFactory.Create(Settings(Endpoint, key), Env(Environments.Production));

        Assert.Equal(new Uri(Endpoint), client.Endpoint);
        Assert.Contains("TokenCredential", CredentialType(client));
    }

    [Fact]
    public void Missing_endpoint_fails()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => CosmosClientFactory.Create(Settings(null, key: "a2V5"), Env(Environments.Production)));

        Assert.Contains("Cosmos:Endpoint", ex.Message);
    }

    [Theory]
    [InlineData("Development", true, true)]
    [InlineData("Development", false, false)]
    [InlineData("Production", true, false)]
    public void Certificate_bypass_needs_both_the_flag_and_Development(string environment, bool flag, bool bypassed)
    {
        using var client = CosmosClientFactory.Create(Settings(Endpoint, "a2V5", flag), Env(environment));

        Assert.Equal(bypassed, client.ClientOptions.HttpClientFactory is not null);
    }

    // The SDK doesn't expose which credential it holds, so read its internal property.
    private static string CredentialType(CosmosClient client) =>
        typeof(CosmosClient)
            .GetProperty("AuthorizationTokenProvider", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(client)!.GetType().Name;

    private static HostingEnvironment Env(string name) => new() { EnvironmentName = name };

    private static IConfiguration Settings(string? endpoint, string? key, bool allowInvalidCert = false) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Cosmos:Endpoint"] = endpoint,
            ["Cosmos:Key"] = key,
            ["Cosmos:AllowInvalidCert"] = allowInvalidCert.ToString(),
        }).Build();
}
