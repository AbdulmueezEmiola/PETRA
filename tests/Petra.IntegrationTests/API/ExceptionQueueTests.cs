extern alias OperationsApiAssembly;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Persistence.Entities;
using Petra.Infrastructure.Queue;
using Petra.IntegrationTests.Fixtures;
using Xunit;
using OperationsApiAssembly::Petra.Operations.Api.Exceptions;

namespace Petra.IntegrationTests.Api;

[Collection(OperationsReadCollection.Name)]
public sealed class ExceptionQueueTests(OperationsReadFixture fx) : IAsyncLifetime
{
    private string _connectionString = null!;
    private PetraDbContext _db = null!;
    private RedisExceptionQueue _queue = null!;

    public async Task InitializeAsync()
    {
        var dbName = $"PetraTest_{GetType().Name}_{Guid.NewGuid():N}";
        _connectionString = new SqlConnectionStringBuilder(fx.Sql.Sql.GetConnectionString())
        {
            InitialCatalog = dbName,
        }.ConnectionString;
        _db = new PetraDbContext(new DbContextOptionsBuilder<PetraDbContext>()
            .UseSqlServer(_connectionString).Options);
        await _db.Database.MigrateAsync();

        _queue = new RedisExceptionQueue(fx.Redis.Redis);
        await ClearQueueAsync();
    }

    public async Task DisposeAsync() => await _db.DisposeAsync();

    [Fact]
    public async Task Unfiltered_first_page_reads_redis_ordered_by_severity_then_age()
    {
        // Seed the Redis queue directly: one Medium (older) and one High (newer).
        // The score puts High before Medium, regardless of age.
        var oldMedium = Entry("VALUE_DATE", "Medium", "2026-12-01T00:00:00Z");
        var newHigh = Entry("IBAN_CHECKSUM", "High", "2026-12-06T00:00:00Z");
        await _queue.EnqueueAsync(oldMedium, CancellationToken.None);
        await _queue.EnqueueAsync(newHigh, CancellationToken.None);

        var service = NewService();
        var result = await service.ListAsync(null, null, fileId: null, page: 0, pageSize: 10, CancellationToken.None);

        Assert.Equal(2, result.Items.Count);
        Assert.Equal("IBAN_CHECKSUM", result.Items[0].RuleCode);   // High first
        Assert.Equal("VALUE_DATE", result.Items[1].RuleCode);     // Medium second
    }

    [Fact]
    public async Task Unfiltered_total_is_the_queue_size_not_the_page_size()
    {
        for (var i = 0; i < 5; i++)
            await _queue.EnqueueAsync(
                Entry("IBAN_CHECKSUM", "High", "2026-12-06T00:00:00Z"),
                CancellationToken.None);

        var service = NewService();
        var result = await service.ListAsync(null, null, fileId: null, page: 0, pageSize: 2, CancellationToken.None);

        Assert.Equal(2, result.Items.Count);   // the page
        Assert.Equal(5, result.Total);          // the queue's size
    }

    [Fact]
    public async Task Severity_filter_reads_sql_and_returns_only_that_severity()
    {
        await SeedSqlExceptionAsync("IBAN_CHECKSUM", "High", "2026-12-06T00:00:00Z", "INV-1", "DE89370400440532013000");
        await SeedSqlExceptionAsync("VALUE_DATE", "Medium", "2026-12-06T00:00:00Z", "INV-2", "DE89370400440532013000");

        var service = NewService();
        var result = await service.ListAsync(status: null, severity: "High", fileId: null, page: 0, pageSize: 10, CancellationToken.None);

        Assert.Single(result.Items);
        Assert.Equal("IBAN_CHECKSUM", result.Items[0].RuleCode);
        Assert.Equal("High", result.Items[0].Severity);
        Assert.Equal(1, result.Total);
    }

    [Fact]
    public async Task Status_filter_reads_sql_and_returns_only_that_status()
    {
        await SeedSqlExceptionAsync("IBAN_CHECKSUM", "High", "2026-12-06T00:00:00Z", "INV-1", "DE89370400440532013000");
        // Mark the first as resolved via a direct update, so the filter has two states to choose from
        var row = await _db.Set<ExceptionEntity>().SingleAsync();
        row.Status = "Resolved";
        await _db.SaveChangesAsync();

        var service = NewService();
        var result = await service.ListAsync(status: "Resolved", severity: null, fileId: null, page: 0, pageSize: 10, CancellationToken.None);

        Assert.Single(result.Items);
        Assert.Equal("Resolved", result.Items[0].Status);
    }

    [Fact]
    public async Task FileId_filter_returns_only_exceptions_from_that_file()
    {
        var firstFileId = await SeedSqlExceptionAsync(
            "CURRENCY", "Medium", "2026-12-06T00:00:00Z", "INV-1", "DE89370400440532013000");
        await SeedSqlExceptionAsync(
            "IBAN_CHECKSUM", "High", "2026-12-06T00:00:00Z", "INV-2", "DE89370400440532013000");

        var service = NewService();
        var result = await service.ListAsync(null, null, fileId: firstFileId, page: 0, pageSize: 10, CancellationToken.None);

        Assert.Single(result.Items);
        Assert.Equal("CURRENCY", result.Items[0].RuleCode);
        Assert.Equal(1, result.Total);
    }

    [Fact]
    public async Task Paging_reads_sql_and_returns_the_second_page()
    {
        for (var i = 0; i < 5; i++)
            await SeedSqlExceptionAsync("IBAN_CHECKSUM", "High", $"2026-12-0{i + 1}T00:00:00Z", $"INV-{i}", "DE89370400440532013000");

        var service = NewService();
        var page0 = await service.ListAsync(null, "High", fileId: null, page: 0, pageSize: 2, CancellationToken.None);
        var page1 = await service.ListAsync(null, "High", fileId: null, page: 1, pageSize: 2, CancellationToken.None);

        Assert.Equal(2, page0.Items.Count);
        Assert.Equal(2, page1.Items.Count);
        Assert.NotEqual(page0.Items[0].ExceptionId, page1.Items[0].ExceptionId);
        Assert.Equal(5, page0.Total);
    }

    [Fact]
    public async Task Summary_masks_the_creditor_iban()
    {
        await SeedSqlExceptionAsync("IBAN_CHECKSUM", "High", "2026-12-06T00:00:00Z", "INV-1", "DE89370400440532013000");

        var service = NewService();
        var result = await service.ListAsync(null, "High", fileId: null, page: 0, pageSize: 10, CancellationToken.None);

        var masked = result.Items[0].CreditorIbanMasked;
        Assert.StartsWith("DE89", masked);
        Assert.EndsWith("3000", masked);
        Assert.DoesNotContain("37040044", masked);   // the middle is stars
        Assert.Contains("*", masked);
    }

    [Fact]
    public async Task Empty_redis_falls_back_to_sql()
    {
        await SeedSqlExceptionAsync("IBAN_CHECKSUM", "High", "2026-12-06T00:00:00Z", "INV-1", "DE89370400440532013000");

        // The queue is empty (cleared in InitializeAsync); the unfiltered first page
        // should fall through to SQL and return the seeded exception.
        var service = NewService();
        var result = await service.ListAsync(null, null, fileId: null, page: 0, pageSize: 10, CancellationToken.None);

        Assert.Single(result.Items);
        Assert.Equal("IBAN_CHECKSUM", result.Items[0].RuleCode);
    }

    private ExceptionQueryService NewService() => new(_db, _queue);

    private static OpenExceptionEntry Entry(string ruleCode, string severity, string raisedAt) => new(
        ExceptionId: Guid.NewGuid(),
        PaymentId: Guid.NewGuid(),
        RuleCode: ruleCode,
        Severity: severity,
        EndToEndId: "INV-X",
        CreditorIbanMasked: "DE89************3000",
        RaisedAt: DateTimeOffset.Parse(raisedAt));

    private async Task<Guid> SeedSqlExceptionAsync(
        string ruleCode, string severity, string raisedAt, string endToEndId, string creditorIban)
    {
        var paymentId = Guid.NewGuid();
        var fileId = Guid.NewGuid();
        _db.PaymentFiles.Add(new PaymentFileEntity
        {
            FileId = fileId,
            ClientId = "ACME",
            ExternalFileId = $"F-{Guid.NewGuid():N}"[..10],
            BlobUri = "https://example/placeholder",
            Sha256 = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            ReceivedAt = DateTimeOffset.Parse("2026-12-06T00:00:00Z"),
        });
        _db.Payments.Add(new PaymentEntity
        {
            PaymentId = paymentId,
            FileId = fileId,
            Seq = 1,
            EndToEndId = endToEndId,
            DebtorIban = "GB82WEST12345698765432",
            CreditorIban = creditorIban,
            Amount = 100m,
            Currency = "EUR",
            ValueDate = new DateOnly(2026, 12, 25),
            Status = "Exception",
        });
        _db.Set<ExceptionEntity>().Add(new ExceptionEntity
        {
            ExceptionId = Guid.NewGuid(),
            PaymentId = paymentId,
            RuleCode = ruleCode,
            Severity = severity,
            Status = "Open",
            Message = "test",
            RaisedAt = DateTimeOffset.Parse(raisedAt),
        });
        await _db.SaveChangesAsync();
        return fileId;
    }

    private async Task ClearQueueAsync()
    {
        var db = fx.Redis.Redis.GetDatabase();
        await db.KeyDeleteAsync(RedisExceptionQueue.OpenKey);
        await db.KeyDeleteAsync(RedisExceptionQueue.DataKey);
    }
}