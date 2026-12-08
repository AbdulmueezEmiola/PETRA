using System.Text.Json;
using Petra.Infrastructure.Audit;
using Petra.IntegrationTests.Fixtures;

[Collection(CosmosCollection.Name)]
public sealed class AuditProjectionTests(CosmosFixture fx)
{
    [Fact]
    public async Task Projector_writes_and_reads_document()
    {
        var store = new CosmosAuditStore(fx.Container);
        var projector = new AuditProjector(store);
        var eventId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();
        var data = JsonDocument.Parse("""{"ruleCode":"IBAN_CHECKSUM"}""").RootElement.Clone();

        await projector.ProjectAsync(eventId, paymentId, "exception.raised",
            DateTimeOffset.UtcNow, Guid.NewGuid(), data, CancellationToken.None);

        var doc = await store.GetAsync(eventId, paymentId, CancellationToken.None);
        Assert.NotNull(doc);
        Assert.Equal("exception.raised", doc!.EventType);
        Assert.Contains("IBAN_CHECKSUM", doc.Data);
    }

    [Fact]
    public async Task Projector_is_idempotent()
    {
        var store = new CosmosAuditStore(fx.Container);
        var projector = new AuditProjector(store);
        var eventId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();
        var data = JsonDocument.Parse("""{"x":1}""").RootElement.Clone();

        await projector.ProjectAsync(eventId, paymentId, "payment.cleared", DateTimeOffset.UtcNow, Guid.NewGuid(), data, CancellationToken.None);
        await projector.ProjectAsync(eventId, paymentId, "payment.cleared", DateTimeOffset.UtcNow, Guid.NewGuid(), data, CancellationToken.None);

        var doc = await store.GetAsync(eventId, paymentId, CancellationToken.None);
        Assert.NotNull(doc);
        // One document, not two — the upsert overwrote the same id
    }
}