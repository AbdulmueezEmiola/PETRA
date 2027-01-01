extern alias FunctionsAssembly;
extern alias OperationsApiAssembly;

using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FunctionsAssembly::Petra.Processing.Functions.Handlers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using OperationsApiAssembly::Petra.Operations.Api.Approvals;
using Petra.Contracts.Events;
using Petra.Domain.Exceptions;
using Petra.Domain.Exceptions.Rules;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Persistence.Entities;
using Petra.Infrastructure.Storage;
using Petra.IntegrationTests.Fixtures;

namespace Petra.IntegrationTests.Persistence;

/// <summary>
/// Each unit of work is hit by one transient failure around its commit: either
/// before SQL commits (so it must run again) or after (so it must not).
/// </summary>
[Collection(SQLCollection.Name)]
public sealed class TransientFailureTests(SQLFixture fx) : IAsyncLifetime
{
    private const string GoodIban = "DE89370400440532013000";
    private const string BadIban = "DE00370400440532013000";

    private string _connectionString = null!;

    public async Task InitializeAsync()
    {
        _connectionString = new SqlConnectionStringBuilder(fx.Sql.GetConnectionString())
        {
            InitialCatalog = $"PetraTest_{GetType().Name}_{Guid.NewGuid():N}",
        }.ConnectionString;
        await using var db = NewContext();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Theory]
    [InlineData(FailurePoint.BeforeCommit)]
    [InlineData(FailurePoint.AfterCommit)]
    public async Task Upload_is_accepted_and_stored_once(FailurePoint point)
    {
        var failure = new FailCommitOnce(point);
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Petra", _connectionString);
            builder.ConfigureServices(services =>
            {
                // No Kafka here: rows stay in the outbox to be counted.
                services.RemoveAll<IHostedService>();
                services.RemoveAll<IFileStore>();
                services.AddSingleton<IFileStore, NullFileStore>();
                services.RemoveAll<DbContextOptions<PetraDbContext>>();
                services.AddDbContext<PetraDbContext>(o => Configure(o, failure));
            });
        });
        using var client = factory.CreateClient();
        var content = new ByteArrayContent(await File.ReadAllBytesAsync("contracts/samples/demo.xml"));
        content.Headers.ContentType = new("application/xml");

        var response = await client.PostAsync("/api/files", content);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.True(failure.Fired);
        var fileId = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("fileId").GetGuid();

        await using var verify = NewContext();
        var file = await verify.PaymentFiles.SingleAsync();
        Assert.Equal(fileId, file.FileId);
        Assert.NotNull(file.ArchivedAt);
        Assert.Equal(3, await verify.Payments.CountAsync());
        Assert.Equal(3, await verify.Outbox.CountAsync());
    }

    [Theory]
    [InlineData(FailurePoint.BeforeCommit, GoodIban)]
    [InlineData(FailurePoint.AfterCommit, GoodIban)]
    [InlineData(FailurePoint.BeforeCommit, BadIban)]
    [InlineData(FailurePoint.AfterCommit, BadIban)]
    public async Task Rule_processing_reports_its_result_and_stores_it_once(FailurePoint point, string creditorIban)
    {
        var clears = creditorIban == GoodIban;
        var paymentId = await SeedPaymentAsync(creditorIban, "Received");
        var failure = new FailCommitOnce(point);
        // One shared context, as in the real DI scope.
        await using var db = NewContext(failure);
        var handler = new PaymentReceivedHandler(
            db, new Inbox(db), [new IbanChecksumRule()], TimeProvider.System,
            NullLogger<PaymentReceivedHandler>.Instance);

        var result = await handler.HandleAsync(
            new EventEnvelope<PaymentReceived>(
                Guid.NewGuid(), EventTypes.PaymentReceived, 1, DateTimeOffset.UtcNow,
                Guid.NewGuid(), paymentId, new PaymentReceived(paymentId)),
            CancellationToken.None);

        Assert.True(failure.Fired);
        Assert.Equal(clears ? HandleResult.Cleared : HandleResult.Exceptional, result);

        await using var verify = NewContext();
        Assert.Equal(clears ? "Cleared" : "Exception", (await verify.Payments.SingleAsync()).Status);
        Assert.Equal(clears ? 1 : 0, await verify.LedgerEntries.CountAsync());
        Assert.Equal(clears ? 0 : 1, await verify.Exceptions.CountAsync());
        Assert.Equal(1, await verify.Inbox.CountAsync());
        Assert.Equal(1, await verify.Outbox.CountAsync());
    }

    [Theory]
    [InlineData(FailurePoint.BeforeCommit)]
    [InlineData(FailurePoint.AfterCommit)]
    public async Task Approval_request_is_created_once(FailurePoint point)
    {
        var exceptionId = await SeedExceptionAsync();
        var failure = new FailCommitOnce(point);
        await using var db = NewContext(failure);

        var result = await new ApprovalService(db, TimeProvider.System)
            .CreateRequestAsync(exceptionId, "aisha", CancellationToken.None);

        Assert.True(failure.Fired);
        Assert.Equal(ApprovalRequestOutcome.Created, result.Outcome);

        await using var verify = NewContext();
        Assert.Equal(1, await verify.ApprovalRequests.CountAsync());
        Assert.Equal("AwaitingApproval", (await verify.Payments.SingleAsync()).Status);
    }

    [Theory]
    [InlineData(FailurePoint.BeforeCommit)]
    [InlineData(FailurePoint.AfterCommit)]
    public async Task Approval_decision_is_applied_once(FailurePoint point)
    {
        var exceptionId = await SeedExceptionAsync();
        await using (var setup = NewContext())
        {
            await new ApprovalService(setup, TimeProvider.System)
                .CreateRequestAsync(exceptionId, "aisha", CancellationToken.None);
        }
        await using var verify = NewContext();
        var requestId = (await verify.ApprovalRequests.AsNoTracking().SingleAsync()).ApprovalRequestId;
        var failure = new FailCommitOnce(point);
        await using var db = NewContext(failure);

        var result = await new ApprovalService(db, TimeProvider.System)
            .DecideAsync(requestId, "Approve", null, "priya", "key-1", CancellationToken.None);

        Assert.True(failure.Fired);
        // Not Replayed or AlreadyDecided: this call is the one that decided it.
        Assert.Equal(ApprovalDecisionOutcome.Decided, result.Outcome);
        Assert.Equal("Approved", (await verify.ApprovalRequests.AsNoTracking().SingleAsync()).Status);
        Assert.Equal("Released", (await verify.Payments.AsNoTracking().SingleAsync()).Status);
        Assert.Equal(1, await verify.Outbox.CountAsync());
    }

    private async Task<Guid> SeedPaymentAsync(string creditorIban, string status)
    {
        await using var db = NewContext();
        var fileId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();
        db.PaymentFiles.Add(new PaymentFileEntity
        {
            FileId = fileId,
            ClientId = "ACME",
            ExternalFileId = "F-1",
            BlobUri = "https://example/x",
            Sha256 = new string('a', 64),
            ReceivedAt = DateTimeOffset.UtcNow,
        });
        db.Payments.Add(new PaymentEntity
        {
            PaymentId = paymentId,
            FileId = fileId,
            Seq = 1,
            EndToEndId = "INV-1001",
            DebtorIban = "GB82WEST12345698765432",
            CreditorIban = creditorIban,
            Amount = 1250m,
            Currency = "EUR",
            ValueDate = new DateOnly(2026, 12, 15),
            Status = status,
        });
        await db.SaveChangesAsync();
        return paymentId;
    }

    private async Task<Guid> SeedExceptionAsync()
    {
        var paymentId = await SeedPaymentAsync(BadIban, "Exception");
        await using var db = NewContext();
        var exceptionId = Guid.NewGuid();
        db.Exceptions.Add(new ExceptionEntity
        {
            ExceptionId = exceptionId,
            PaymentId = paymentId,
            RuleCode = "IBAN_CHECKSUM",
            Severity = "High",
            Status = "Open",
            Message = "IBAN check digit is invalid.",
            RaisedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync();
        return exceptionId;
    }

    private void Configure(DbContextOptionsBuilder options, params IInterceptor[] interceptors) =>
        options.UseSqlServer(_connectionString, sql => sql.EnableRetryOnFailure())
            .AddInterceptors(interceptors);

    private PetraDbContext NewContext(params IInterceptor[] interceptors)
    {
        var options = new DbContextOptionsBuilder<PetraDbContext>();
        Configure(options, interceptors);
        return new PetraDbContext(options.Options);
    }

    public enum FailurePoint { BeforeCommit, AfterCommit }

    /// <summary>
    /// Fails the first commit with a TimeoutException, which EF's SQL Server
    /// strategy treats as transient (SqlException has no public constructor).
    /// </summary>
    private sealed class FailCommitOnce(FailurePoint point) : DbTransactionInterceptor
    {
        public bool Fired { get; private set; }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction, TransactionEventData eventData,
            InterceptionResult result, CancellationToken cancellationToken = default)
        {
            FailAt(FailurePoint.BeforeCommit);
            return ValueTask.FromResult(result);
        }

        public override Task TransactionCommittedAsync(
            DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            FailAt(FailurePoint.AfterCommit);
            return Task.CompletedTask;
        }

        private void FailAt(FailurePoint current)
        {
            if (Fired || current != point) return;
            Fired = true;
            throw new TimeoutException($"Simulated connection loss: {point}");
        }
    }

    private sealed class NullFileStore : IFileStore
    {
        public string GetUri(string blobPath) => $"https://example/{blobPath}";
        public Task UploadAsync(string blobPath, Stream content, CancellationToken ct) => Task.CompletedTask;
    }
}
