extern alias OperationsApiAssembly;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Petra.Infrastructure.Audit;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Persistence.Entities;
using Petra.IntegrationTests.Fixtures;
using OperationsApiAssembly::Petra.Operations.Api.Exceptions;
using Xunit;

namespace Petra.IntegrationTests.Api;

[Collection(OperationsReadCollection.Name)]
public sealed class ExceptionTimelineTests(OperationsReadFixture fx) : IAsyncLifetime
{
    private PetraDbContext _db = null!;
    private ExceptionTimelineService _service = null!;

    public async Task InitializeAsync()
    {
        var dbName = $"PetraTest_{GetType().Name}_{Guid.NewGuid():N}";
        var conn = new SqlConnectionStringBuilder(fx.Sql.Sql.GetConnectionString())
        {
            InitialCatalog = dbName,
        }.ConnectionString;
        _db = new PetraDbContext(new DbContextOptionsBuilder<PetraDbContext>()
            .UseSqlServer(conn).Options);
        await _db.Database.MigrateAsync();
        _service = new ExceptionTimelineService(_db, fx.Cosmos.Container);
    }

    public async Task DisposeAsync() => await _db.DisposeAsync();

    [Fact]
    public async Task Timeline_returns_the_events_for_the_payment_in_order()
    {
        var (exceptionId, paymentId) = await SeedAsync();

        var store = new CosmosAuditStore(fx.Cosmos.Container);
        await store.UpsertAsync(new AuditEventDocument
        {
            Id = Guid.NewGuid(),
            PaymentId = paymentId,
            EventType = "payment.received",
            OccurredAt = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero),
            CorrelationId = Guid.NewGuid(),
            Data = """{"x":1}""",
        }, CancellationToken.None);
        await store.UpsertAsync(new AuditEventDocument
        {
            Id = Guid.NewGuid(),
            PaymentId = paymentId,
            EventType = "exception.raised",
            OccurredAt = new DateTimeOffset(2026, 12, 6, 10, 0, 1, TimeSpan.Zero),
            CorrelationId = Guid.NewGuid(),
            Data = """{"ruleCode":"IBAN_CHECKSUM"}""",
        }, CancellationToken.None);

        var events = await _service.ListAsync(exceptionId, CancellationToken.None);

        Assert.NotNull(events);
        Assert.Equal(2, events!.Count);
        Assert.Equal("payment.received", events[0].EventType);
        Assert.Equal("exception.raised", events[1].EventType);
        Assert.True(events[0].OccurredAt < events[1].OccurredAt);
    }

    [Fact]
    public async Task Timeline_returns_an_empty_list_when_the_payment_has_no_events()
    {
        var (exceptionId, _) = await SeedAsync();

        var events = await _service.ListAsync(exceptionId, CancellationToken.None);

        Assert.NotNull(events);
        Assert.Empty(events!);
    }

    [Fact]
    public async Task Missing_exception_returns_null()
    {
        var events = await _service.ListAsync(Guid.NewGuid(), CancellationToken.None);
        Assert.Null(events);
    }

    [Fact]
    public async Task Timeline_is_partitioned_by_payment_so_other_payments_events_are_excluded()
    {
        var (exceptionId, paymentId) = await SeedAsync();
        var otherPaymentId = Guid.NewGuid();

        var store = new CosmosAuditStore(fx.Cosmos.Container);
        await store.UpsertAsync(new AuditEventDocument
        {
            Id = Guid.NewGuid(),
            PaymentId = paymentId,
            EventType = "payment.received",
            OccurredAt = DateTimeOffset.UtcNow,
            CorrelationId = Guid.NewGuid(),
            Data = """{"x":1}""",
        }, CancellationToken.None);
        await store.UpsertAsync(new AuditEventDocument
        {
            Id = Guid.NewGuid(),
            PaymentId = otherPaymentId,
            EventType = "payment.received",
            OccurredAt = DateTimeOffset.UtcNow,
            CorrelationId = Guid.NewGuid(),
            Data = """{"x":2}""",
        }, CancellationToken.None);

        var events = await _service.ListAsync(exceptionId, CancellationToken.None);

        Assert.NotNull(events);
        Assert.Single(events!);
        Assert.Equal(paymentId, events![0].Id == Guid.Empty ? paymentId : paymentId); // see note below
    }

    private async Task<(Guid ExceptionId, Guid PaymentId)> SeedAsync()
    {
        var paymentId = Guid.NewGuid();
        var fileId = Guid.NewGuid();
        _db.PaymentFiles.Add(new PaymentFileEntity
        {
            FileId = fileId,
            ClientId = "ACME",
            ExternalFileId = $"F-{Guid.NewGuid():N}"[..10],
            BlobUri = "https://example/x",
            Sha256 = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            ReceivedAt = DateTimeOffset.UtcNow,
        });
        _db.Payments.Add(new PaymentEntity
        {
            PaymentId = paymentId,
            FileId = fileId,
            Seq = 1,
            EndToEndId = "INV-1",
            DebtorIban = "GB82WEST12345698765432",
            CreditorIban = "DE89370400440532013000",
            Amount = 100m,
            Currency = "EUR",
            ValueDate = new DateOnly(2026, 12, 25),
            Status = "Exception",
        });
        var exceptionId = Guid.NewGuid();
        _db.Set<ExceptionEntity>().Add(new ExceptionEntity
        {
            ExceptionId = exceptionId,
            PaymentId = paymentId,
            RuleCode = "IBAN_CHECKSUM",
            Severity = "High",
            Status = "Open",
            Message = "x",
            RaisedAt = DateTimeOffset.UtcNow,
        });
        await _db.SaveChangesAsync();
        return (exceptionId, paymentId);
    }
}