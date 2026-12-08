extern alias FunctionsAssembly;

using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Petra.Contracts.Events;
using Petra.Domain.Exceptions;
using Petra.Domain.Exceptions.Rules;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Persistence.Entities;
using Petra.IntegrationTests.Fixtures;
using Microsoft.Extensions.Time.Testing;
using Xunit;
using FunctionsAssembly::Petra.Processing.Functions.Handlers;

namespace Petra.IntegrationTests.Handlers;

[Collection(SQLCollection.Name)]
public sealed class PaymentReceivedHandlerTests(SQLFixture fx) : IAsyncLifetime
{
    private string _connectionString = null!;
    private PetraDbContext _db = null!;
    private FakeTimeProvider _clock = null!;

    public async Task InitializeAsync()
    {
        var dbName = $"PetraTest_{GetType().Name}_{Guid.NewGuid():N}";
        _connectionString = new SqlConnectionStringBuilder(fx.Sql.GetConnectionString())
        {
            InitialCatalog = dbName,
        }.ConnectionString;
        _db = NewContext();
        await _db.Database.MigrateAsync();
        _clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));
    }

    public async Task DisposeAsync() => await _db.DisposeAsync();

    [Fact]
    public async Task Valid_payment_clears_and_writes_ledger_and_outbox()
    {
        var payment = await SeedPaymentAsync("INV-1001", 1250m, "DE89370400440532013000");
        var envelope = EnvelopeFor(payment.PaymentId);

        var handler = NewHandler();
        var result = await handler.HandleAsync(envelope, CancellationToken.None);

        Assert.Equal(HandleResult.Cleared, result);

        await using var verify = NewContext();
        var p = await verify.Payments.SingleAsync(x => x.PaymentId == payment.PaymentId);
        Assert.Equal("Cleared", p.Status);

        var ledger = await verify.Set<LedgerEntryEntity>().ToListAsync();
        Assert.Single(ledger);
        Assert.Equal("Cleared", ledger[0].Type);
        Assert.Equal(1250m, ledger[0].Amount);

        var outbox = await verify.Outbox.ToListAsync();
        Assert.Single(outbox);
        Assert.Equal(EventTypes.PaymentCleared, outbox[0].Topic);
        Assert.Null(outbox[0].PublishedAt);
    }

    [Fact]
    public async Task Bad_iban_raises_exception_and_does_not_clear()
    {
        var payment = await SeedPaymentAsync("INV-1002", 980.50m, "DE00370400440532013000");
        var envelope = EnvelopeFor(payment.PaymentId);

        var result = await NewHandler().HandleAsync(envelope, CancellationToken.None);

        Assert.Equal(HandleResult.Exceptional, result);

        await using var verify = NewContext();
        var p = await verify.Payments.SingleAsync(x => x.PaymentId == payment.PaymentId);
        Assert.Equal("Exception", p.Status);

        var ex = await verify.Set<ExceptionEntity>().ToListAsync();
        Assert.Single(ex);
        Assert.Equal("IBAN_CHECKSUM", ex[0].RuleCode);
        Assert.Equal("High", ex[0].Severity);
        Assert.Equal("Open", ex[0].Status);

        var outbox = await verify.Outbox.ToListAsync();
        Assert.Single(outbox);
        Assert.Equal(EventTypes.ExceptionRaised, outbox[0].Topic);
    }

    [Fact]
    public async Task Two_failures_raise_two_exceptions_and_two_events()
    {
        // Bad IBAN and a value date in the past
        var payment = await SeedPaymentAsync("INV-1001", 1250m, "DE00370400440532013000", valueDate: new DateOnly(2020, 1, 1));
        var result = await NewHandler().HandleAsync(EnvelopeFor(payment.PaymentId), CancellationToken.None);

        Assert.Equal(HandleResult.Exceptional, result);

        await using var verify = NewContext();
        var ex = await verify.Set<ExceptionEntity>().OrderBy(e => e.RuleCode).ToListAsync();
        Assert.Equal(2, ex.Count);
        Assert.Contains(ex, e => e.RuleCode == "IBAN_CHECKSUM");
        Assert.Contains(ex, e => e.RuleCode == "VALUE_DATE");

        var outbox = await verify.Outbox.ToListAsync();
        Assert.Equal(2, outbox.Count);
        Assert.All(outbox, o => Assert.Equal(EventTypes.ExceptionRaised, o.Topic));
    }

    [Fact]
    public async Task Replay_is_a_noop()
    {
        var payment = await SeedPaymentAsync("INV-1001", 1250m, "DE89370400440532013000");
        var envelope = EnvelopeFor(payment.PaymentId);

        var first = await NewHandler().HandleAsync(envelope, CancellationToken.None);
        Assert.Equal(HandleResult.Cleared, first);

        var second = await NewHandler().HandleAsync(envelope, CancellationToken.None);
        Assert.Equal(HandleResult.Skipped, second);

        await using var verify = NewContext();
        Assert.Single(await verify.Set<LedgerEntryEntity>().ToListAsync());
        Assert.Empty(await verify.Set<ExceptionEntity>().ToListAsync());
        Assert.Single(await verify.Outbox.ToListAsync());
    }

    [Fact]
    public async Task Deterministic_event_ids_for_cleared()
    {
        var payment = await SeedPaymentAsync("INV-1001", 1250m, "DE89370400440532013000");

        // Run twice on two fresh databases is overkill; instead assert the derived id matches the helper.
        await NewHandler().HandleAsync(EnvelopeFor(payment.PaymentId), CancellationToken.None);

        await using var verify = NewContext();
        var outbox = await verify.Outbox.SingleAsync();
        var expected = EventIdDeriver.Derive(payment.PaymentId, EventTypes.PaymentCleared);
        Assert.Equal(expected, outbox.EventId);
    }

    [Fact]
    public async Task Duplicate_of_prior_payment_is_flagged()
    {
        var first = await SeedPaymentAsync("INV-1001", 1250m, "DE89370400440532013000");
        await NewHandler().HandleAsync(EnvelopeFor(first.PaymentId), CancellationToken.None);

        // A second, byte-identical payment (different PaymentId, same fields)
        var second = await SeedPaymentAsync("INV-1001", 1250m, "DE89370400440532013000");
        var result = await NewHandler().HandleAsync(EnvelopeFor(second.PaymentId), CancellationToken.None);

        Assert.Equal(HandleResult.Exceptional, result);

        await using var verify = NewContext();
        var ex = await verify.Set<ExceptionEntity>()
            .Where(e => e.PaymentId == second.PaymentId).ToListAsync();
        Assert.Single(ex);
        Assert.Equal("DUPLICATE", ex[0].RuleCode);
    }

    private PaymentReceivedHandler NewHandler() => new(
        NewContext(),
        new Inbox(NewContext()),
        new IPaymentRule[]
        {
            new IbanChecksumRule(),
            new DuplicateRule(),
            new ValueDateRule(),
            new AmountLimitRule(),
            new CurrencyRule(),
            new ReconMismatchRule(),
        },
        _clock,
        NullLogger<PaymentReceivedHandler>.Instance);

    private async Task<PaymentEntity> SeedPaymentAsync(
        string endToEndId, decimal amount, string creditorIban, DateOnly? valueDate = null)
    {
        var fileId = Guid.NewGuid();
        _db.PaymentFiles.Add(new PaymentFileEntity
        {
            FileId = fileId,
            ClientId = "ACME",
            ExternalFileId = $"F-{Guid.NewGuid():N}"[..10],
            BlobUri = "https://example/placeholder",
            Sha256 = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            ReceivedAt = _clock.GetUtcNow(),
        });
        var payment = new PaymentEntity
        {
            PaymentId = Guid.NewGuid(),
            FileId = fileId,
            Seq = 1,
            EndToEndId = endToEndId,
            DebtorIban = "GB82WEST12345698765432",
            CreditorIban = creditorIban,
            Amount = amount,
            Currency = "EUR",
            ValueDate = valueDate ?? new DateOnly(2026, 12, 15),
            Status = "Received",
        };
        _db.Payments.Add(payment);
        await _db.SaveChangesAsync();
        return payment;
    }

    private static EventEnvelope<PaymentReceived> EnvelopeFor(Guid paymentId) => new(
        EventId: Guid.NewGuid(),
        Type: EventTypes.PaymentReceived,
        Version: 1,
        OccurredAt: DateTimeOffset.UtcNow,
        CorrelationId: Guid.NewGuid(),
        PaymentId: paymentId,
        Data: new PaymentReceived(paymentId));

    private PetraDbContext NewContext() =>
        new(new DbContextOptionsBuilder<PetraDbContext>().UseSqlServer(_connectionString).Options);
}