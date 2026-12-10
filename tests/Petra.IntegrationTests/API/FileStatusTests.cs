using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Persistence.Entities;
using Petra.Ingestion.Api.Files;
using Petra.IntegrationTests.Fixtures;
using Xunit;

namespace Petra.IntegrationTests.Api;

[Collection(OperationsReadCollection.Name)]
public sealed class FileStatusTests(OperationsReadFixture fx) : IAsyncLifetime
{
    private PetraDbContext _db = null!;
    private FileStatusService _service = null!;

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
        _service = new FileStatusService(_db);
    }

    public async Task DisposeAsync() => await _db.DisposeAsync();

    [Fact]
    public async Task All_payments_received_is_received()
    {
        var fileId = await SeedFileAsync(("Received", "INV-1"), ("Received", "INV-2"));

        var status = await _service.GetAsync(fileId, CancellationToken.None);

        Assert.NotNull(status);
        Assert.Equal("Received", status!.Status);
        Assert.Equal(2, status.PaymentCount);
        Assert.Equal(2, status.PendingCount);
        Assert.Equal(0, status.ClearedCount);
        Assert.Equal(0, status.ExceptionCount);
    }

    [Fact]
    public async Task Some_payments_processed_is_processing()
    {
        var fileId = await SeedFileAsync(
            ("Cleared", "INV-1"),
            ("Exception", "INV-2"),
            ("Received", "INV-3"));

        var status = await _service.GetAsync(fileId, CancellationToken.None);

        Assert.NotNull(status);
        Assert.Equal("Processing", status!.Status);
        Assert.Equal(3, status.PaymentCount);
        Assert.Equal(1, status.PendingCount);
        Assert.Equal(1, status.ClearedCount);
        Assert.Equal(1, status.ExceptionCount);
    }

    [Fact]
    public async Task All_payments_processed_is_complete()
    {
        var fileId = await SeedFileAsync(
            ("Cleared", "INV-1"),
            ("Exception", "INV-2"));

        var status = await _service.GetAsync(fileId, CancellationToken.None);

        Assert.NotNull(status);
        Assert.Equal("Complete", status!.Status);
        Assert.Equal(2, status.PaymentCount);
        Assert.Equal(0, status.PendingCount);
        Assert.Equal(1, status.ClearedCount);
        Assert.Equal(1, status.ExceptionCount);
    }

    [Fact]
    public async Task Missing_file_returns_null()
    {
        var status = await _service.GetAsync(Guid.NewGuid(), CancellationToken.None);
        Assert.Null(status);
    }

    private async Task<Guid> SeedFileAsync(params (string Status, string EndToEndId)[] payments)
    {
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
        for (var i = 0; i < payments.Length; i++)
        {
            _db.Payments.Add(new PaymentEntity
            {
                PaymentId = Guid.NewGuid(),
                FileId = fileId,
                Seq = i + 1,
                EndToEndId = payments[i].EndToEndId,
                DebtorIban = "GB82WEST12345698765432",
                CreditorIban = "DE89370400440532013000",
                Amount = 100m,
                Currency = "EUR",
                ValueDate = new DateOnly(2026, 12, 25),
                Status = payments[i].Status,
            });
        }
        await _db.SaveChangesAsync();
        return fileId;
    }
}