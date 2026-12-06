using Testcontainers.Azurite;

namespace Petra.IntegrationTests.Fixtures;

public sealed class AzuriteContainerFixture : IAsyncLifetime
{
    public AzuriteContainer Azurite { get; private set; } = null!;

    public async Task InitializeAsync()
    {

        Azurite = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite:latest")
            .Build();
        await Azurite.StartAsync();
    }

    public async Task DisposeAsync()
    {
        await Azurite.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class AzuriteCollection : ICollectionFixture<AzuriteContainerFixture>
{
    public const string Name = "Azurite";
}