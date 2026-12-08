using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Persistence.Entities;
using Petra.IntegrationTests.Fixtures;
using Xunit;

namespace Petra.IntegrationTests.Persistence;

[Collection(SQLCollection.Name)]
public sealed class ConstraintTests(SQLFixture fx) : IAsyncLifetime
{
    private string _connectionString = null!;
    private PetraDbContext _db = null!;

    public async Task InitializeAsync()
    {
        var dbName = $"PetraTest_{GetType().Name}_{Guid.NewGuid():N}";
        _connectionString = new SqlConnectionStringBuilder(fx.Sql.GetConnectionString())
        {
            InitialCatalog = dbName,
        }.ConnectionString;

        _db = new PetraDbContext(new DbContextOptionsBuilder<PetraDbContext>()
            .UseSqlServer(_connectionString).Options);
        await _db.Database.MigrateAsync();
    }

    public async Task DisposeAsync() => await _db.DisposeAsync();

    [Fact]
    public async Task Exception_unique_on_payment_and_rule()
    {
        var paymentId = Guid.NewGuid();
        var options = new DbContextOptionsBuilder<PetraDbContext>()
            .UseSqlServer(_connectionString).Options;

        await using (var db1 = new PetraDbContext(options))
        {
            db1.Exceptions.Add(NewException(paymentId, "IBAN_CHECKSUM"));
            await db1.SaveChangesAsync();
        }

        await using (var db2 = new PetraDbContext(options))
        {
            db2.Exceptions.Add(NewException(paymentId, "IBAN_CHECKSUM"));
            await Assert.ThrowsAsync<DbUpdateException>(() => db2.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task Inbox_unique_on_consumer_and_event()
    {
        var eventId = Guid.NewGuid();
        var options = new DbContextOptionsBuilder<PetraDbContext>()
            .UseSqlServer(_connectionString).Options;

        await using (var db1 = new PetraDbContext(options))
        {
            db1.Inbox.Add(new InboxEntity { Consumer = "rules", EventId = eventId, ProcessedAt = DateTimeOffset.UtcNow });
            await db1.SaveChangesAsync();
        }

        await using (var db2 = new PetraDbContext(options))
        {
            db2.Inbox.Add(new InboxEntity { Consumer = "rules", EventId = eventId, ProcessedAt = DateTimeOffset.UtcNow });
            await Assert.ThrowsAsync<DbUpdateException>(() => db2.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task ExpectedPayment_seed_exists()
    {
        var rows = await _db.Set<ExpectedPaymentEntity>().ToListAsync();
        Assert.Contains(rows, r => r.ClientId == "ACME" && r.EndToEndId == "INV-1001");
        Assert.Contains(rows, r => r.ClientId == "ACME" && r.EndToEndId == "INV-1002");
    }

    private static ExceptionEntity NewException(Guid paymentId, string ruleCode) => new()
    {
        ExceptionId = Guid.NewGuid(),
        PaymentId = paymentId,
        RuleCode = ruleCode,
        Severity = "High",
        Status = "Open",
        Message = "test",
        RaisedAt = DateTimeOffset.UtcNow,
    };
}