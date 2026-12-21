extern alias McpAssembly;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Persistence.Entities;
using Petra.IntegrationTests.Fixtures;
using McpAssembly::Petra.Mcp.Reconciliation;
using Xunit;

namespace Petra.IntegrationTests.Mcp;

[Collection(McpCollection.Name)]
public sealed class McpReconciliationReaderTests(McpFixture fx) : IAsyncLifetime
{
    private PetraDbContext _db = null!;
    private McpReconciliationReader _reader = null!;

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
        _reader = new McpReconciliationReader(_db);

        _db.ExpectedPayments.AddRange(
            new ExpectedPaymentEntity { Id = Guid.NewGuid(), ClientId = "ACME", EndToEndId = "INV-2001", Amount = 500m, Currency = "EUR" },
            new ExpectedPaymentEntity { Id = Guid.NewGuid(), ClientId = "GLOBEX", EndToEndId = "INV-3001", Amount = 100.00m, Currency = "USD" },
            new ExpectedPaymentEntity { Id = Guid.NewGuid(), ClientId = "INITECH", EndToEndId = "INV-4001", Amount = 9999m, Currency = "GBP" });
        await _db.SaveChangesAsync();
    }

    public async Task DisposeAsync() => await _db.DisposeAsync();

    [Fact]
    public async Task Exact_match_with_no_mismatches()
    {
        var result = await _reader.FindMatchesAsync("INV-2001", "ACME", "EUR", 500m, CancellationToken.None);

        Assert.NotNull(result.ExactMatch);
        Assert.False(result.ExactMatch!.AmountMismatch);
        Assert.False(result.ExactMatch.CurrencyMismatch);
        Assert.False(result.ExactMatch.ClientMismatch);
        Assert.Empty(result.NearMatches);
    }

    [Fact]
    public async Task Exact_match_reports_amount_currency_and_client_mismatches()
    {
        var result = await _reader.FindMatchesAsync("INV-2001", "OTHER-CLIENT", "USD", 999m, CancellationToken.None);

        Assert.NotNull(result.ExactMatch);
        Assert.True(result.ExactMatch!.AmountMismatch);
        Assert.True(result.ExactMatch.CurrencyMismatch);
        Assert.True(result.ExactMatch.ClientMismatch);
    }

    [Fact]
    public async Task Near_match_by_amount_tolerance_when_no_exact_match()
    {
        var result = await _reader.FindMatchesAsync("INV-9999", "GLOBEX", "USD", 100.50m, CancellationToken.None);

        Assert.Null(result.ExactMatch);
        var candidate = Assert.Single(result.NearMatches);
        Assert.Equal("INV-3001", candidate.EndToEndId);
        Assert.Equal("AmountTolerance", candidate.Reason);
    }

    [Fact]
    public async Task Near_match_by_similar_end_to_end_id_when_no_exact_match()
    {
        // INV-4002 is a one-character typo of the seeded INV-4001; it also
        // happens to be a one-character typo of the pre-existing demo seed
        // row INV-1002 (migration SeedExpectedPayments), so both are
        // legitimate candidates - this asserts the one this test owns is
        // among them, rather than requiring it to be the only one.
        var result = await _reader.FindMatchesAsync("INV-4002", "UNRELATED-CLIENT", "JPY", 1m, CancellationToken.None);

        Assert.Null(result.ExactMatch);
        var candidate = Assert.Single(result.NearMatches, c => c.EndToEndId == "INV-4001");
        Assert.Equal("SimilarEndToEndId", candidate.Reason);
    }

    [Fact]
    public async Task No_match_and_no_candidates()
    {
        var result = await _reader.FindMatchesAsync("ZZZZZZZZ", "NOBODY", "XXX", 1m, CancellationToken.None);

        Assert.Null(result.ExactMatch);
        Assert.Empty(result.NearMatches);
    }

    [Fact]
    public async Task Matching_is_read_only()
    {
        var expectedPaymentsBefore = await _db.ExpectedPayments.CountAsync();
        var paymentsBefore = await _db.Payments.CountAsync();

        await _reader.FindMatchesAsync("INV-2001", "ACME", "EUR", 500m, CancellationToken.None);
        await _reader.FindMatchesAsync("INV-9999", "GLOBEX", "USD", 100.50m, CancellationToken.None);

        Assert.Equal(expectedPaymentsBefore, await _db.ExpectedPayments.CountAsync());
        Assert.Equal(paymentsBefore, await _db.Payments.CountAsync());
    }
}
