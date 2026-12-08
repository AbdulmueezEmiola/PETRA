extern alias CoreBankingMockAssembly;

using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Petra.IntegrationTests.Fixtures;

public sealed class CoreBankingMockFixture : IAsyncLifetime
{
    private WebApplicationFactory<CoreBankingMockAssembly.Program> _factory = null!;
    public HttpClient Client { get; private set; } = null!;

    public Task InitializeAsync()
    {
        _factory = new WebApplicationFactory<CoreBankingMockAssembly.Program>();
        Client = _factory.CreateClient();
        Client.BaseAddress = new Uri("http://localhost");
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        Client.Dispose();
        await _factory.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class CoreBankingMockCollection : ICollectionFixture<CoreBankingMockFixture>
{
    public const string Name = "CoreBankingMock";
}