using Petra.IntegrationTests.Fixtures;
using Xunit;

namespace Petra.IntegrationTests.Fixtures;

public sealed class DemoFlowFixture : IAsyncLifetime
{
    public AllContainersFixture Containers { get; } = new();
    public CoreBankingMockFixture Mock { get; } = new();

    public async Task InitializeAsync()
    {
        await Containers.InitializeAsync();
        await Mock.InitializeAsync();
    }

    public async Task DisposeAsync()
    {
        await Mock.DisposeAsync();
        await Containers.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class DemoFlowCollection : ICollectionFixture<DemoFlowFixture>
{
    public const string Name = "DemoFlow";
}