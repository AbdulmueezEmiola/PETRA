extern alias OperationsApiAssembly;
using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Petra.Infrastructure.Persistence;
using Petra.IntegrationTests.Fixtures;
using StackExchange.Redis;
using Xunit;

namespace Petra.IntegrationTests.Api;

[Collection(OperationsReadCollection.Name)]
public sealed class DevAuthTests : IAsyncLifetime
{
    private readonly OperationsReadFixture _fx;
    private WebApplicationFactory<OperationsApiAssembly.Program> _factory = null!;
    private string _connectionString = null!;

    public DevAuthTests(OperationsReadFixture fx) => _fx = fx;

    public async Task InitializeAsync()
    {
        var dbName = $"PetraTest_{GetType().Name}_{Guid.NewGuid():N}";
        _connectionString = new SqlConnectionStringBuilder(_fx.Sql.Sql.GetConnectionString())
        {
            InitialCatalog = dbName,
        }.ConnectionString;

        _factory = new WebApplicationFactory<OperationsApiAssembly.Program>()
            .WithWebHostBuilder(builder =>
            {
                // As deployed: not Development, with header identities chosen explicitly.
                builder.UseEnvironment("Production");
                builder.UseSetting("Auth:Mode", "DevHeader");
                builder.UseSetting("Cosmos:Endpoint", "https://unused.example/");
                builder.UseSetting("ConnectionStrings:Petra", _connectionString);
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IConnectionMultiplexer>();
                    services.AddSingleton<IConnectionMultiplexer>(_fx.Redis.Redis);
                });
            });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetraDbContext>();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task No_headers_returns_401()
    {
        using var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/exceptions");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Operator_header_returns_200()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Dev-User", "abdul");
        client.DefaultRequestHeaders.Add("X-Dev-Role", "Operator");
        var response = await client.GetAsync("/api/exceptions");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Approver_header_returns_200_for_read()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Dev-User", "sarah");
        client.DefaultRequestHeaders.Add("X-Dev-Role", "Approver");
        var response = await client.GetAsync("/api/exceptions");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_role_returns_401()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Dev-User", "eve");
        client.DefaultRequestHeaders.Add("X-Dev-Role", "Admin");
        var response = await client.GetAsync("/api/exceptions");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}