extern alias OperationsApiAssembly;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Persistence.Entities;
using Petra.IntegrationTests.Fixtures;
using OperationsApiAssembly::Petra.Operations.Api.Exceptions;
using Xunit;

namespace Petra.IntegrationTests.Api;

[Collection(OperationsReadCollection.Name)]
public sealed class ExceptionDetailTests(OperationsReadFixture fx) : IAsyncLifetime
{
    private PetraDbContext _db = null!;
    private ExceptionDetailService _service = null!;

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
        _service = new ExceptionDetailService(_db);
    }

    public async Task DisposeAsync() => await _db.DisposeAsync();

    [Fact]
    public async Task Detail_returns_the_exception_the_payment_and_the_ledger()
    {
        var (exceptionId, paymentId) = await SeedAsync();

        var detail = await _service.GetAsync(exceptionId, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.Equal("IBAN_CHECKSUM", detail!.RuleCode);
        Assert.Equal("INV-1001", detail.Payment.EndToEndId);
        Assert.Equal("DE89370400440532013000", detail.Payment.CreditorIban);  // full, not masked
        Assert.Single(detail.Ledger);
        Assert.Equal("Cleared", detail.Ledger[0].Type);
    }

    [Fact]
    public async Task Missing_exception_returns_null()
    {
        var detail = await _service.GetAsync(Guid.NewGuid(), CancellationToken.None);
        Assert.Null(detail);
    }

    private async Task<(Guid ExceptionId, Guid PaymentId)> SeedAsync()
    {
        var paymentId = Guid.NewGuid();
        var fileId = Guid.NewGuid();
        _db.PaymentFiles.Add(new PaymentFileEntity
        {
            FileId = fileId,
            ClientId = "ACME",
            ExternalFileId = "F-1",
            BlobUri = "https://example/x",
            Sha256 = new string('a', 64),
            ReceivedAt = DateTimeOffset.UtcNow,
        });
        _db.Payments.Add(new PaymentEntity
        {
            PaymentId = paymentId,
            FileId = fileId,
            Seq = 1,
            EndToEndId = "INV-1001",
            DebtorIban = "GB82WEST12345698765432",
            CreditorIban = "DE89370400440532013000",
            Amount = 1250m,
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
            Message = "IBAN check digit is invalid.",
            RaisedAt = DateTimeOffset.UtcNow,
        });
        _db.Set<LedgerEntryEntity>().Add(new LedgerEntryEntity
        {
            EntryId = Guid.NewGuid(),
            PaymentId = paymentId,
            Type = "Cleared",
            Amount = 1250m,
            Currency = "EUR",
            CreatedAt = DateTimeOffset.UtcNow,
        });
        await _db.SaveChangesAsync();
        return (exceptionId, paymentId);
    }
}