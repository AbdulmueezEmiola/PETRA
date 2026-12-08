using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Petra.Infrastructure.Persistence;
using Petra.IntegrationTests.Fixtures;
using Xunit;

namespace Petra.IntegrationTests.Persistence;

[Collection(SQLCollection.Name)]
public sealed class InboxTests(SQLFixture fx) : IAsyncLifetime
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
    public async Task First_claim_succeeds()
    {
        var inbox = new Inbox(_db);
        var eventId = Guid.NewGuid();

        var claimed = await inbox.TryClaimAsync("rules", eventId, CancellationToken.None);

        Assert.True(claimed);
        Assert.Single(await _db.Inbox.ToListAsync());
    }

    [Fact]
    public async Task Second_claim_of_same_event_fails()
    {
        var eventId = Guid.NewGuid();

        // First claim commits, so the row is durable.
        using (var db1 = NewContext())
        {
            var inbox1 = new Inbox(db1);
            await using var tx1 = await db1.Database.BeginTransactionAsync();
            Assert.True(await inbox1.TryClaimAsync("rules", eventId, CancellationToken.None));
            await tx1.CommitAsync();
        }

        // Second claim: a different context, so EF has no memory of the first.
        // The PK rejects the insert, and TryClaimAsync returns false.
        await using (var db2 = NewContext())
        {
            var inbox2 = new Inbox(db2);
            await using var tx2 = await db2.Database.BeginTransactionAsync();
            Assert.False(await inbox2.TryClaimAsync("rules", eventId, CancellationToken.None));
            // The failed insert must not poison the transaction — commit should succeed
            // (nothing to commit, but it must not throw).
            await tx2.CommitAsync();
        }
    }

    [Fact]
    public async Task Different_consumer_can_claim_same_event()
    {
        var eventId = Guid.NewGuid();

        using (var db1 = NewContext())
        {
            await using var tx1 = await db1.Database.BeginTransactionAsync();
            Assert.True(await new Inbox(db1).TryClaimAsync("rules", eventId, CancellationToken.None));
            await tx1.CommitAsync();
        }

        // A different consumer is a different (Consumer, EventId) key, so it can claim.
        await using (var db2 = NewContext())
        {
            await using var tx2 = await db2.Database.BeginTransactionAsync();
            Assert.True(await new Inbox(db2).TryClaimAsync("audit", eventId, CancellationToken.None));
            await tx2.CommitAsync();
        }
    }

    [Fact]
    public async Task Rollback_after_claim_leaves_no_row()
    {
        var eventId = Guid.NewGuid();

        await using (var db = NewContext())
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            var claimed = await new Inbox(db).TryClaimAsync("rules", eventId, CancellationToken.None);
            Assert.True(claimed);

            // Roll back — the Inbox insert should be undone.
            await tx.RollbackAsync();
        }

        await using (var verify = NewContext())
        {
            Assert.Empty(await verify.Inbox.ToListAsync());

            // And the event can be claimed again, because the rollback undid the claim.
            await using var tx = await verify.Database.BeginTransactionAsync();
            Assert.True(await new Inbox(verify).TryClaimAsync("rules", eventId, CancellationToken.None));
            await tx.CommitAsync();
        }
    }

    private PetraDbContext NewContext() =>
        new(new DbContextOptionsBuilder<PetraDbContext>().UseSqlServer(_connectionString).Options);
}