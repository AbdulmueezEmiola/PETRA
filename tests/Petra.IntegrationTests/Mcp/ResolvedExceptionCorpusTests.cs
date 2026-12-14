extern alias McpAssembly;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Persistence.Entities;
using Petra.IntegrationTests.Fixtures;
using McpAssembly::Petra.Mcp.SemanticMemory;
using Xunit;

namespace Petra.IntegrationTests.Mcp;

[Collection(McpCollection.Name)]
public sealed class ResolvedExceptionCorpusTests(McpFixture fx) : IAsyncLifetime
{
    private PetraDbContext _db = null!;
    private ResolvedExceptionCorpus _corpus = null!;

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
        _corpus = new ResolvedExceptionCorpus(_db);
    }

    public async Task DisposeAsync() => await _db.DisposeAsync();

    [Fact]
    public async Task Ranks_a_textually_similar_resolved_case_above_an_unrelated_one()
    {
        var queryId = await SeedExceptionAsync("IBAN_CHECKSUM", "IBAN check digit is invalid.", status: "Open");
        var similarId = await SeedExceptionAsync("IBAN_CHECKSUM", "IBAN check digit is invalid.", status: "Resolved");
        await SeedApprovalAsync(similarId, "Approved", "Checked with client, IBAN was a typo, corrected and released.");
        var unrelatedId = await SeedExceptionAsync("DUPLICATE", "Payment appears to duplicate a prior settlement.", status: "Resolved");
        await SeedApprovalAsync(unrelatedId, "Rejected", "Confirmed duplicate, rejected.");

        var results = await _corpus.FindSimilarAsync(queryId, topK: 5, CancellationToken.None);

        Assert.Equal(2, results.Count);
        Assert.Equal(similarId, results[0].Case.ExceptionId);
        Assert.True(results[0].Score > results[1].Score);
    }

    [Fact]
    public async Task Excludes_resolved_exceptions_without_a_decided_approval_request()
    {
        var queryId = await SeedExceptionAsync("IBAN_CHECKSUM", "IBAN check digit is invalid.", status: "Open");
        var pendingId = await SeedExceptionAsync("IBAN_CHECKSUM", "IBAN check digit is invalid.", status: "AwaitingApproval");
        await SeedApprovalAsync(pendingId, "Pending", reason: null);

        var results = await _corpus.FindSimilarAsync(queryId, topK: 5, CancellationToken.None);

        Assert.Empty(results);
    }

    [Fact]
    public async Task No_resolved_cases_returns_empty()
    {
        var queryId = await SeedExceptionAsync("CURRENCY", "Unsupported currency code.", status: "Open");

        var results = await _corpus.FindSimilarAsync(queryId, topK: 5, CancellationToken.None);

        Assert.Empty(results);
    }

    private async Task<Guid> SeedExceptionAsync(string ruleCode, string message, string status)
    {
        var paymentId = Guid.NewGuid();
        var fileId = Guid.NewGuid();
        var suffix = paymentId.ToString("N")[..8];
        _db.PaymentFiles.Add(new PaymentFileEntity
        {
            FileId = fileId,
            ClientId = "ACME",
            ExternalFileId = $"F-{suffix}",
            BlobUri = "https://example/x",
            Sha256 = Guid.NewGuid().ToString("N").PadRight(64, 'a'),
            ReceivedAt = DateTimeOffset.UtcNow,
        });
        _db.Payments.Add(new PaymentEntity
        {
            PaymentId = paymentId,
            FileId = fileId,
            Seq = 1,
            EndToEndId = $"INV-{suffix}",
            DebtorIban = "GB82WEST12345698765432",
            CreditorIban = "DE89370400440532013000",
            Amount = 1250m,
            Currency = "EUR",
            ValueDate = new DateOnly(2026, 12, 25),
            Status = status,
        });
        var exceptionId = Guid.NewGuid();
        _db.Set<ExceptionEntity>().Add(new ExceptionEntity
        {
            ExceptionId = exceptionId,
            PaymentId = paymentId,
            RuleCode = ruleCode,
            Severity = "High",
            Status = status,
            Message = message,
            RaisedAt = DateTimeOffset.UtcNow,
        });
        await _db.SaveChangesAsync();
        return exceptionId;
    }

    private async Task SeedApprovalAsync(Guid exceptionId, string status, string? reason)
    {
        var exception = await _db.Set<ExceptionEntity>()
            .SingleAsync(e => e.ExceptionId == exceptionId);
        _db.Set<ApprovalRequestEntity>().Add(new ApprovalRequestEntity
        {
            ApprovalRequestId = Guid.NewGuid(),
            ExceptionId = exceptionId,
            PaymentId = exception.PaymentId,
            RequestedBy = "operator1",
            RequestedAt = DateTimeOffset.UtcNow,
            Status = status,
            DecidedBy = status == "Pending" ? null : "approver1",
            DecidedAt = status == "Pending" ? null : DateTimeOffset.UtcNow,
            Reason = reason,
        });
        await _db.SaveChangesAsync();
    }
}
