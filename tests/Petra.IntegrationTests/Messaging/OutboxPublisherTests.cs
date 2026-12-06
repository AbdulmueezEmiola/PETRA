using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Petra.Infrastructure.Messaging;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Persistence.Entities;
using Petra.IntegrationTests.Fakes;
using Petra.IntegrationTests.Fixtures;
using Xunit;

namespace Petra.IntegrationTests.Messaging;

[Collection(SQLCollection.Name)]
public sealed class OutboxPublisherTests(SQLFixture fx) : IAsyncLifetime
{
    private PetraDbContext _db = null!;
    private ServiceProvider _services = null!;
    private FakeKafkaProducer _producer = null!;

    public async Task InitializeAsync()
    {
        var dbName = $"PetraTest_{GetType().Name}_{Guid.NewGuid():N}"[..60];
        var connString = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(fx.Sql.GetConnectionString())
        {
            InitialCatalog = dbName,
        }.ConnectionString;

        var options = new DbContextOptionsBuilder<PetraDbContext>()
            .UseSqlServer(connString)
            .Options;
        _db = new PetraDbContext(options);
        await _db.Database.MigrateAsync();

        _producer = new FakeKafkaProducer();

        var sc = new ServiceCollection();
        sc.AddScoped(_ => new PetraDbContext(options));
        _services = sc.BuildServiceProvider();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _services.DisposeAsync();
    }

    [Fact]
    public async Task ProcessOnceAsync_publishes_and_marks_two_rows()
    {
        _db.Outbox.AddRange(
            NewRow("payment.received", "k1", "payload-1"),
            NewRow("payment.received", "k2", "payload-2"));
        await _db.SaveChangesAsync();

        var sut = new OutboxPublisher(_services, _producer, NullLogger<OutboxPublisher>.Instance);
        var count = await sut.ProcessOnceAsync(CancellationToken.None);

        Assert.Equal(2, count);
        Assert.Equal(2, _producer.Published.Count);
        Assert.All(_producer.Published, p => Assert.Equal("payment.received", p.Topic));

        var rows = await _db.Outbox.AsNoTracking().ToListAsync();
        Assert.All(rows, r => Assert.NotNull(r.PublishedAt));
    }

    [Fact]
    public async Task ProcessOnceAsync_leaves_row_unpublished_when_producer_fails()
    {
        _db.Outbox.Add(NewRow("payment.received", "k1", "payload-1"));
        await _db.SaveChangesAsync();

        _producer.ShouldThrow = true;

        var sut = new OutboxPublisher(_services, _producer, NullLogger<OutboxPublisher>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => sut.ProcessOnceAsync(CancellationToken.None));

        var row = await _db.Outbox.AsNoTracking().SingleAsync();
        Assert.Null(row.PublishedAt);
        Assert.Empty(_producer.Published);
    }

    private static OutboxEntity NewRow(string topic, string key, string payload) => new()
    {
        EventId = Guid.NewGuid(),
        Topic = topic,
        Key = key,
        Payload = payload,
        OccurredAt = DateTimeOffset.UtcNow,
    };
}