extern alias OperationsApiAssembly;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Persistence.Entities;
using Petra.IntegrationTests.Fixtures;
using StackExchange.Redis;
using Xunit;

namespace Petra.IntegrationTests.Api;

[Collection(OperationsReadCollection.Name)]
public sealed class ApprovalsTests : IAsyncLifetime
{
    private readonly OperationsReadFixture _fx;
    private WebApplicationFactory<OperationsApiAssembly.Program> _factory = null!;
    private PetraDbContext _db = null!;

    public ApprovalsTests(OperationsReadFixture fx) => _fx = fx;

    public async Task InitializeAsync()
    {
        var dbName = $"PetraTest_{GetType().Name}_{Guid.NewGuid():N}";
        var connectionString = new SqlConnectionStringBuilder(_fx.Sql.Sql.GetConnectionString())
        {
            InitialCatalog = dbName,
        }.ConnectionString;

        _factory = new WebApplicationFactory<OperationsApiAssembly.Program>()
            .WithWebHostBuilder(builder =>
            {
                // As deployed: not Development, with header identities chosen explicitly.
                builder.UseEnvironment("Production");
                builder.UseSetting("Auth:Mode", "DevHeader");
                builder.UseSetting("Cosmos:Endpoint", "https://unused.example/");
                builder.UseSetting("ConnectionStrings:Petra", connectionString);
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IConnectionMultiplexer>();
                    services.AddSingleton<IConnectionMultiplexer>(_fx.Redis.Redis);
                });
            });

        _db = new PetraDbContext(new DbContextOptionsBuilder<PetraDbContext>()
            .UseSqlServer(connectionString).Options);
        await _db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task CreateApprovalRequest_succeeds_and_moves_payment_to_AwaitingApproval()
    {
        var (exceptionId, paymentId) = await SeedExceptionAsync();
        using var client = OperatorClient("abdul");

        var response = await client.PostAsync($"/api/exceptions/{exceptionId}/approval-requests", null);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var payment = await _db.Payments.AsNoTracking().SingleAsync(p => p.PaymentId == paymentId);
        Assert.Equal("AwaitingApproval", payment.Status);
    }

    [Fact]
    public async Task CreateApprovalRequest_missing_exception_returns_404()
    {
        using var client = OperatorClient("abdul");

        var response = await client.PostAsync($"/api/exceptions/{Guid.NewGuid()}/approval-requests", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task CreateApprovalRequest_wrong_role_returns_403()
    {
        var (exceptionId, _) = await SeedExceptionAsync();
        using var client = ApproverClient("sarah");

        var response = await client.PostAsync($"/api/exceptions/{exceptionId}/approval-requests", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CreateApprovalRequest_duplicate_returns_409()
    {
        var (exceptionId, _) = await SeedExceptionAsync();
        using var client = OperatorClient("abdul");
        await client.PostAsync($"/api/exceptions/{exceptionId}/approval-requests", null);

        var second = await client.PostAsync($"/api/exceptions/{exceptionId}/approval-requests", null);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Decision_approve_resolves_the_exception_and_writes_an_outbox_row()
    {
        var (exceptionId, paymentId) = await SeedExceptionAsync();
        var requestId = await RequestApprovalAsync(exceptionId);
        using var client = ApproverClient("sarah");

        var response = await DecideAsync(client, requestId, "Approve", idempotencyKey: Guid.NewGuid().ToString());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payment = await _db.Payments.AsNoTracking().SingleAsync(p => p.PaymentId == paymentId);
        Assert.Equal("Released", payment.Status);

        var exception = await _db.Exceptions.AsNoTracking().SingleAsync(e => e.ExceptionId == exceptionId);
        Assert.Equal("Resolved", exception.Status);

        var outboxRow = await _db.Outbox.AsNoTracking().SingleAsync(o => o.Topic == "exception.resolved");
        Assert.Equal(paymentId.ToString(), outboxRow.Key);
    }

    [Fact]
    public async Task Decision_reject_moves_the_payment_to_Rejected()
    {
        var (exceptionId, paymentId) = await SeedExceptionAsync();
        var requestId = await RequestApprovalAsync(exceptionId);
        using var client = ApproverClient("sarah");

        var response = await DecideAsync(client, requestId, "Reject", idempotencyKey: Guid.NewGuid().ToString());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payment = await _db.Payments.AsNoTracking().SingleAsync(p => p.PaymentId == paymentId);
        Assert.Equal("Rejected", payment.Status);
    }

    [Fact]
    public async Task Decision_missing_idempotency_key_returns_400()
    {
        var (exceptionId, _) = await SeedExceptionAsync();
        var requestId = await RequestApprovalAsync(exceptionId);
        using var client = ApproverClient("sarah");

        var response = await client.PostAsJsonAsync(
            $"/api/approvals/{requestId}/decision", new { decision = "Approve" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Decision_self_approval_returns_403()
    {
        var (exceptionId, _) = await SeedExceptionAsync();
        var requestId = await RequestApprovalAsync(exceptionId, requestedBy: "abdul");
        using var client = ApproverClient("abdul");

        var response = await DecideAsync(client, requestId, "Approve", idempotencyKey: Guid.NewGuid().ToString());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Decision_by_an_operator_returns_403()
    {
        var (exceptionId, _) = await SeedExceptionAsync();
        var requestId = await RequestApprovalAsync(exceptionId, requestedBy: "abdul");
        using var client = OperatorClient("sarah");

        var response = await DecideAsync(client, requestId, "Approve", idempotencyKey: Guid.NewGuid().ToString());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Approval_endpoints_without_an_identity_return_401()
    {
        using var client = _factory.CreateClient();

        var request = await client.PostAsync($"/api/exceptions/{Guid.NewGuid()}/approval-requests", null);
        var decision = await DecideAsync(client, Guid.NewGuid(), "Approve", idempotencyKey: Guid.NewGuid().ToString());

        Assert.Equal(HttpStatusCode.Unauthorized, request.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, decision.StatusCode);
    }

    [Fact]
    public async Task Decision_already_decided_returns_409_but_the_same_key_replays_the_result()
    {
        var (exceptionId, _) = await SeedExceptionAsync();
        var requestId = await RequestApprovalAsync(exceptionId);
        using var client = ApproverClient("sarah");
        var key = Guid.NewGuid().ToString();

        var first = await DecideAsync(client, requestId, "Approve", key);
        var replay = await DecideAsync(client, requestId, "Approve", key);
        var conflicting = await DecideAsync(client, requestId, "Approve", Guid.NewGuid().ToString());

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, conflicting.StatusCode);
    }

    [Fact]
    public async Task Decision_two_concurrent_decisions_only_one_succeeds()
    {
        var (exceptionId, _) = await SeedExceptionAsync();
        var requestId = await RequestApprovalAsync(exceptionId);
        using var approve = ApproverClient("sarah");
        using var reject = ApproverClient("marcus");

        var responses = await Task.WhenAll(
            DecideAsync(approve, requestId, "Approve", Guid.NewGuid().ToString()),
            DecideAsync(reject, requestId, "Reject", Guid.NewGuid().ToString()));

        var statuses = responses.Select(r => r.StatusCode).ToArray();
        Assert.Single(statuses, HttpStatusCode.OK);
        Assert.Single(statuses, s => s != HttpStatusCode.OK);
    }

    [Fact]
    public async Task GetApprovalRequest_none_yet_returns_404()
    {
        var (exceptionId, _) = await SeedExceptionAsync();
        using var client = OperatorClient("abdul");

        var response = await client.GetAsync($"/api/exceptions/{exceptionId}/approval-request");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetApprovalRequest_after_a_decision_reflects_it()
    {
        var (exceptionId, _) = await SeedExceptionAsync();
        var requestId = await RequestApprovalAsync(exceptionId, requestedBy: "abdul");
        using var approver = ApproverClient("sarah");
        await DecideAsync(approver, requestId, "Approve", Guid.NewGuid().ToString());
        using var client = OperatorClient("abdul");

        var response = await client.GetAsync($"/api/exceptions/{exceptionId}/approval-request");
        var body = await response.Content.ReadFromJsonAsync<FetchedApprovalRequest>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(requestId, body!.ApprovalRequestId);
        Assert.Equal("Approved", body.Status);
        Assert.Equal("sarah", body.DecidedBy);
    }

    private async Task<Guid> RequestApprovalAsync(Guid exceptionId, string requestedBy = "abdul")
    {
        using var client = OperatorClient(requestedBy);
        var response = await client.PostAsync($"/api/exceptions/{exceptionId}/approval-requests", null);
        var body = await response.Content.ReadFromJsonAsync<CreatedApprovalRequest>();
        return body!.ApprovalRequestId;
    }

    private static Task<HttpResponseMessage> DecideAsync(
        HttpClient client, Guid requestId, string decision, string idempotencyKey)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, $"/api/approvals/{requestId}/decision")
        {
            Content = JsonContent.Create(new { decision }),
        };
        message.Headers.Add("Idempotency-Key", idempotencyKey);
        return client.SendAsync(message);
    }

    private HttpClient OperatorClient(string user) => DevClient(user, "Operator");
    private HttpClient ApproverClient(string user) => DevClient(user, "Approver");

    private HttpClient DevClient(string user, string role)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Dev-User", user);
        client.DefaultRequestHeaders.Add("X-Dev-Role", role);
        return client;
    }

    private async Task<(Guid ExceptionId, Guid PaymentId)> SeedExceptionAsync()
    {
        var paymentId = Guid.NewGuid();
        var fileId = Guid.NewGuid();
        _db.PaymentFiles.Add(new PaymentFileEntity
        {
            FileId = fileId,
            ClientId = "ACME",
            ExternalFileId = $"F-{Guid.NewGuid():N}"[..10],
            BlobUri = "https://example/x",
            Sha256 = Guid.NewGuid().ToString("N").PadRight(64, 'a'),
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
        await _db.SaveChangesAsync();
        return (exceptionId, paymentId);
    }

    private sealed record CreatedApprovalRequest(Guid ApprovalRequestId);

    private sealed record FetchedApprovalRequest(Guid ApprovalRequestId, string Status, string? DecidedBy);
}
