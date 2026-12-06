using System.Net;
using Azure.Storage.Blobs;
using Confluent.Kafka;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Petra.Infrastructure.Persistence;
using Petra.IntegrationTests.Fixtures;
using Testcontainers.Azurite;
using Xunit;

namespace Petra.IntegrationTests.Api;

[Collection(AllContainersCollection.Name)]
public sealed class FilesEndpointTests : IAsyncLifetime
{
    private readonly AllContainersFixture _fx;
    private WebApplicationFactory<Program> _factory = null!;
    private string _databaseName = null!;

    public FilesEndpointTests(AllContainersFixture fx) => _fx = fx;

    public async Task InitializeAsync()
    {
        // Per-class unique database on the shared SQL container.
        // Safe under parallelism: another class gets a different catalog.
        _databaseName = $"PetraTest_{GetType().Name}_{Guid.NewGuid():N}"[..60];

        var connectionString = new SqlConnectionStringBuilder(_fx.Sql.GetConnectionString())
        {
            InitialCatalog = _databaseName,
        }.ConnectionString;

        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<DbContextOptions<PetraDbContext>>();
                    services.AddDbContext<PetraDbContext>(opts =>
                        opts.UseSqlServer(connectionString));

                    services.RemoveAll<BlobServiceClient>();
                    services.AddSingleton(new BlobServiceClient(
                        AzuriteConnectionString(_fx.Azurite)));

                    services.RemoveAll<IProducer<string, string>>();
                    services.AddSingleton<IProducer<string, string>>(_ =>
                        new ProducerBuilder<string, string>(new ProducerConfig
                        {
                            BootstrapServers = _fx.Kafka.GetBootstrapAddress(),
                        }).Build());
                });
            });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetraDbContext>();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Upload_demo_file_returns_202_and_writes_three_outbox_rows()
    {
        using var client = _factory.CreateClient();
        var bytes = await File.ReadAllBytesAsync("contracts/samples/demo.xml");

        var response = await client.PostAsync("/api/files", XmlContent(bytes));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetraDbContext>();
        var outbox = await db.Outbox.ToListAsync();
        Assert.Equal(3, outbox.Count);
        Assert.All(outbox, r => Assert.Equal("payment.received", r.Topic));
    }

    [Fact]
    public async Task Upload_same_file_twice_returns_409()
    {
        using var client = _factory.CreateClient();

        // Unique fileId so this test's first upload is not a 409 caused by
        // the 202 test's upload sharing this class's database.
        var uniqueId = $"D{Guid.NewGuid():N}"[..10];
        var xml = (await File.ReadAllTextAsync("contracts/samples/demo.xml"))
            .Replace("F-0001", uniqueId);
        var bytes = System.Text.Encoding.UTF8.GetBytes(xml);

        var first = await client.PostAsync("/api/files", XmlContent(bytes));
        var second = await client.PostAsync("/api/files", XmlContent(bytes));

        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Upload_malformed_xml_returns_400()
    {
        using var client = _factory.CreateClient();
        var bytes = "<PaymentFile/>"u8.ToArray();

        var response = await client.PostAsync("/api/files", XmlContent(bytes));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static ByteArrayContent XmlContent(byte[] bytes)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new("application/xml");
        return content;
    }

    private static string AzuriteConnectionString(AzuriteContainer azurite) =>
        "DefaultEndpointsProtocol=http;" +
        "AccountName=devstoreaccount1;" +
        "AccountKey=Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==;" +
        $"BlobEndpoint={azurite.GetBlobEndpoint()};";
}