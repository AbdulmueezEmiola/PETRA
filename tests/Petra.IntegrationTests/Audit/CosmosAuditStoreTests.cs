using Petra.Infrastructure.Audit;
using Petra.IntegrationTests.Fixtures;
using Xunit;

namespace Petra.IntegrationTests.Audit;

[Collection(CosmosCollection.Name)]
public sealed class CosmosAuditStoreTests(CosmosFixture fx)
{
    [Fact]
    public async Task Upsert_then_read_roundtrips()
    {
        var store = new CosmosAuditStore(fx.Container);
        var doc = new AuditEventDocument
        {
            Id = Guid.NewGuid(),
            PaymentId = Guid.NewGuid(),
            EventType = "payment.cleared",
            OccurredAt = DateTimeOffset.UtcNow,
            CorrelationId = Guid.NewGuid(),
            Data = """{"x":1}""",
        };

        await store.UpsertAsync(doc, CancellationToken.None);

        var read = await store.GetAsync(doc.Id, doc.PaymentId, CancellationToken.None);
        Assert.NotNull(read);
        Assert.Equal(doc.EventType, read!.EventType);
        Assert.Equal(doc.Data, read.Data);
    }

    [Fact]
    public async Task Upsert_is_idempotent()
    {
        var store = new CosmosAuditStore(fx.Container);
        var doc = new AuditEventDocument
        {
            Id = Guid.NewGuid(),
            PaymentId = Guid.NewGuid(),
            EventType = "exception.raised",
            OccurredAt = DateTimeOffset.UtcNow,
            CorrelationId = Guid.NewGuid(),
            Data = """{"ruleCode":"DUPLICATE"}""",
        };

        await store.UpsertAsync(doc, CancellationToken.None);
        await store.UpsertAsync(doc, CancellationToken.None); // no throw, same document

        var read = await store.GetAsync(doc.Id, doc.PaymentId, CancellationToken.None);
        Assert.NotNull(read);
        Assert.Equal(doc.Id, read!.Id);
    }

    [Fact]
    public async Task Get_missing_returns_null()
    {
        var store = new CosmosAuditStore(fx.Container);
        var missing = await store.GetAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);
        Assert.Null(missing);
    }
}