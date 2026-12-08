extern alias FunctionsAssembly;

using System.Text.Json;
using Azure.Storage.Blobs;
using Confluent.Kafka;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Petra.Contracts.Events;
using Petra.Domain.Exceptions.Rules;
using Petra.Infrastructure.CoreBanking;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Persistence.Entities;
using Petra.IntegrationTests.Fixtures;
using FunctionsAssembly::Petra.Processing.Functions.Handlers;

using Xunit;
using Petra.Domain.Exceptions;
using Testcontainers.Azurite;

namespace Petra.IntegrationTests.EndToEnd;

[Collection(DemoFlowCollection.Name)]
public sealed class DemoFlowTests : IAsyncLifetime
{
    private readonly DemoFlowFixture _fixture;
    private readonly AllContainersFixture _fx;
    private readonly CoreBankingMockFixture _mock;
    private WebApplicationFactory<Program> _factory = null!;
    private string _databaseName = null!;
    private string _connectionString = null!;

    public DemoFlowTests(DemoFlowFixture fixture)
    {
        _fixture = fixture;
        _fx = fixture.Containers;
        _mock = fixture.Mock;
    }

    public async Task InitializeAsync()
    {
        _databaseName = $"PetraTest_{GetType().Name}_{Guid.NewGuid():N}";
        _connectionString = new SqlConnectionStringBuilder(_fx.Sql.GetConnectionString())
        {
            InitialCatalog = _databaseName,
        }.ConnectionString;

        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<DbContextOptions<PetraDbContext>>();
                    services.AddDbContext<PetraDbContext>(o => o.UseSqlServer(_connectionString));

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
    public async Task Demo_file_clears_one_payment_raises_two_exceptions_and_replay_is_noop()
    {
        // 1. Upload demo.xml
        using var client = _factory.CreateClient();
        var bytes = await File.ReadAllBytesAsync("contracts/samples/demo.xml");
        var upload = await client.PostAsync("/api/files", XmlContent(bytes));
        Assert.Equal(System.Net.HttpStatusCode.Accepted, upload.StatusCode);

        // 2. Drain the outbox: three payment.received rows, one per payment
        var envelopes = await ReadPaymentReceivedEnvelopesAsync();
        Assert.Equal(3, envelopes.Count);

        // 3. Process each through the handler
        var results = new List<HandleResult>();
        foreach (var env in envelopes)
        {
            var handler = NewHandler();
            var r = await handler.HandleAsync(env, CancellationToken.None);
            results.Add(r);
            Console.WriteLine($"[DIAG] Payment {env.PaymentId}: {r}");
        }

        Assert.Equal(1, results.Count(r => r == HandleResult.Cleared));
        Assert.Equal(2, results.Count(r => r == HandleResult.Exceptional));

        // 4. Assert the money state
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetraDbContext>();

            var payments = await db.Payments.ToListAsync();
            Assert.Equal(3, payments.Count);
            Assert.Single(payments, p => p.Status == "Cleared");
            Assert.Equal(2, payments.Count(p => p.Status == "Exception"));

            var ledger = await db.Set<LedgerEntryEntity>().ToListAsync();
            Assert.Single(ledger);
            Assert.Equal("Cleared", ledger[0].Type);

            var exceptions = await db.Set<ExceptionEntity>().ToListAsync();
            Assert.Equal(2, exceptions.Count);
            Assert.Contains(exceptions, e => e.RuleCode == "IBAN_CHECKSUM");
            Assert.Contains(exceptions, e => e.RuleCode == "DUPLICATE");
            Assert.All(exceptions, e => Assert.Equal("Open", e.Status));

            var outbox = await db.Outbox.ToListAsync();
            // 3 payment.received (drained above, still in the table) + 3 new (cleared + 2 exceptions)
            Assert.Equal(6, outbox.Count);
            Assert.Equal(1, outbox.Count(o => o.Topic == EventTypes.PaymentCleared));
            Assert.Equal(2, outbox.Count(o => o.Topic == EventTypes.ExceptionRaised));
        }

        // 5. Replay: each event is Skipped by the Inbox, nothing changes
        var replayResults = new List<HandleResult>();
        foreach (var env in envelopes)
        {
            var handler = NewHandler();
            replayResults.Add(await handler.HandleAsync(env, CancellationToken.None));
        }

        Assert.All(replayResults, r => Assert.Equal(HandleResult.Skipped, r));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetraDbContext>();
            Assert.Single(await db.Set<LedgerEntryEntity>().ToListAsync());
            Assert.Equal(2, (await db.Set<ExceptionEntity>().ToListAsync()).Count);
            Assert.Equal(6, (await db.Outbox.ToListAsync()).Count);
        }

        // 6. The cleared payment posts to the in-process core-banking mock
        var clearedEnvelope = (await ReadPaymentClearedEnvelopeAsync())!;
        var coreBanking = new SoapCoreBankingClient(_mock.Client);
        var post = await coreBanking.PostAsync(new CoreBankingPostRequest(
            clearedEnvelope.PaymentId,
            clearedEnvelope.Data.EndToEndId,
            clearedEnvelope.Data.Amount,
            clearedEnvelope.Data.Currency,
            IdempotencyKey: clearedEnvelope.EventId),
            CancellationToken.None);

        Assert.True(post.Posted);
    }

    private PaymentReceivedHandler NewHandler()
    {
        var options = new DbContextOptionsBuilder<PetraDbContext>()
            .UseSqlServer(_connectionString).Options;
        var db = new PetraDbContext(options);
        return new PaymentReceivedHandler(
            db,
            new Inbox(db),
            new IPaymentRule[]
            {
                new IbanChecksumRule(),
                new DuplicateRule(),
                new ValueDateRule(),
                new AmountLimitRule(),
                new CurrencyRule(),
                new ReconMismatchRule(),
            },
            new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero)),
            NullLogger<PaymentReceivedHandler>.Instance);
    }

    private async Task<List<EventEnvelope<PaymentReceived>>> ReadPaymentReceivedEnvelopesAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetraDbContext>();
        var rows = await db.Outbox
            .Where(o => o.Topic == EventTypes.PaymentReceived)
            .OrderBy(o => o.Sequence)
            .ToListAsync();

        var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        return rows.Select(r => JsonSerializer.Deserialize<EventEnvelope<PaymentReceived>>(r.Payload, json)!).ToList();
    }

    private async Task<EventEnvelope<PaymentCleared>?> ReadPaymentClearedEnvelopeAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetraDbContext>();
        var row = await db.Outbox.SingleAsync(o => o.Topic == EventTypes.PaymentCleared);
        var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        return JsonSerializer.Deserialize<EventEnvelope<PaymentCleared>>(row.Payload, json);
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