using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Petra.Contracts.Events;
using Petra.Domain.Exceptions;
using Petra.Domain.Exceptions.Rules;
using Petra.Domain.Payments;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Persistence.Entities;

namespace Petra.Processing.Functions.Handlers;

public sealed class PaymentReceivedHandler(
    PetraDbContext db,
    Inbox inbox,
    IEnumerable<IPaymentRule> rules,
    TimeProvider clock,
    ILogger<PaymentReceivedHandler> logger) : IEventHandler<PaymentReceived>
{
    private const string Consumer = "rules";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public async Task<HandleResult> HandleAsync(
        EventEnvelope<PaymentReceived> envelope,
        CancellationToken ct)
    {
        // Fixed before the transaction so that a retry writes the same rows.
        // Each rule yields at most one outcome, so one exception id per rule is enough.
        var ledgerEntryId = Guid.NewGuid();
        var exceptionIds = rules.Select(_ => Guid.NewGuid()).ToList();

        return await db.ExecuteInRetryableTransactionAsync(
            token => HandleCoreAsync(envelope, ledgerEntryId, exceptionIds, token),
            // Skipped and Orphan roll back; for Orphan that also releases the claim.
            shouldCommit: r => r is HandleResult.Cleared or HandleResult.Exceptional,
            wasCommitted: token => db.Inbox.AnyAsync(
                i => i.Consumer == Consumer && i.EventId == envelope.EventId, token),
            ct);
    }

    private async Task<HandleResult> HandleCoreAsync(
        EventEnvelope<PaymentReceived> envelope,
        Guid ledgerEntryId,
        IReadOnlyList<Guid> exceptionIds,
        CancellationToken ct)
    {
        // 1. Claim
        if (!await inbox.TryClaimAsync(Consumer, envelope.EventId, ct))
        {
            logger.LogInformation("Event {EventId} already processed; skipping.", envelope.EventId);
            return HandleResult.Skipped;
        }

        // 2. Load payment
        var entity = await db.Payments.SingleOrDefaultAsync(p => p.PaymentId == envelope.PaymentId, ct);
        if (entity is null)
        {
            logger.LogError("Payment {PaymentId} not found for event {EventId}.", envelope.PaymentId, envelope.EventId);
            return HandleResult.Orphan;
        }

        // 3. Build RuleContext
        var context = await BuildRuleContextAsync(entity, ct);

        // 4. Map to domain
        var payment = ToDomain(entity);

        // 5. Evaluate
        var outcomes = new List<RuleOutcome>();
        foreach (var rule in rules)
        {
            var outcome = rule.Evaluate(payment, context);
            if (outcome is not null) outcomes.Add(outcome);
        }

        // 6. Persist
        if (outcomes.Count == 0)
        {
            PaymentStateMachine.Transition(payment, PaymentStatus.Cleared);
            entity.Status = payment.Status.ToString();

            db.Set<LedgerEntryEntity>().Add(new LedgerEntryEntity
            {
                EntryId = ledgerEntryId,
                PaymentId = entity.PaymentId,
                Type = "Cleared",
                Amount = entity.Amount,
                Currency = entity.Currency,
                CreatedAt = clock.GetUtcNow(),
            });

            AddOutbox(
                topic: EventTypes.PaymentCleared,
                eventId: EventIdDeriver.Derive(entity.PaymentId, EventTypes.PaymentCleared),
                paymentId: entity.PaymentId,
                correlationId: envelope.CorrelationId,
                data: new PaymentCleared(entity.PaymentId, EndToEndId: entity.EndToEndId,
        Amount: entity.Amount,
        Currency: entity.Currency));
        }
        else
        {
            PaymentStateMachine.Transition(payment, PaymentStatus.Exception);
            entity.Status = payment.Status.ToString();

            foreach (var (outcome, exceptionId) in outcomes.Zip(exceptionIds))
            {
                db.Set<ExceptionEntity>().Add(new ExceptionEntity
                {
                    ExceptionId = exceptionId,
                    PaymentId = entity.PaymentId,
                    RuleCode = outcome.RuleCode,
                    Severity = outcome.Severity.ToString(),
                    Status = "Open",
                    Message = outcome.Message,
                    RaisedAt = clock.GetUtcNow(),
                });

                AddOutbox(
                    topic: EventTypes.ExceptionRaised,
                    eventId: EventIdDeriver.Derive(exceptionId, EventTypes.ExceptionRaised),
                    paymentId: entity.PaymentId,
                    correlationId: envelope.CorrelationId,
                    data: new ExceptionRaised(ExceptionId: exceptionId,
                        RuleCode: outcome.RuleCode,
                        Severity: outcome.Severity.ToString(),
                        EndToEndId: entity.EndToEndId,
                        CreditorIbanMasked: IbanMasker.Mask(entity.CreditorIban)));
            }
        }

        await db.SaveChangesAsync(ct);
        return outcomes.Count == 0 ? HandleResult.Cleared : HandleResult.Exceptional;
    }

    private async Task<RuleContext> BuildRuleContextAsync(PaymentEntity entity, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var windowStart = now.AddDays(-7);

        // Client + received-at come from PaymentFiles; join.
        var clientId = await db.PaymentFiles
            .Where(f => f.FileId == entity.FileId)
            .Select(f => f.ClientId)
            .SingleAsync(ct);

        var prior = await (
            from p in db.Payments
            join f in db.PaymentFiles on p.FileId equals f.FileId
            where f.ClientId == clientId
               && f.ReceivedAt >= windowStart
               && p.PaymentId != entity.PaymentId
               && p.Status != "Received"
            select p
        ).ToListAsync(ct);

        var expected = await db.Set<ExpectedPaymentEntity>()
            .Where(e => e.ClientId == clientId)
            .Select(e => new ExpectedPayment(e.EndToEndId, e.Amount, e.Currency))
            .ToListAsync(ct);

        // Sprint 3 synthetic client policy. Sprint 5 replaces with a policy table.
        var allowed = new[] { "EUR", "USD", "GBP" };
        var limit = 10_000m;

        return new RuleContext
        {
            Now = now,
            PriorPayments = prior.Select(ToDomain).ToList(),
            AllowedCurrencies = allowed,
            AmountLimit = limit,
            ExpectedPayments = expected,
        };
    }

    private void AddOutbox<T>(string topic, Guid eventId, Guid paymentId, Guid correlationId, T data)
    {
        var envelope = new EventEnvelope<T>(
            EventId: eventId,
            Type: topic,
            Version: 1,
            OccurredAt: clock.GetUtcNow(),
            CorrelationId: correlationId,
            PaymentId: paymentId,
            Data: data);

        db.Outbox.Add(new OutboxEntity
        {
            EventId = eventId,
            Topic = topic,
            Key = paymentId.ToString(),
            Payload = JsonSerializer.Serialize(envelope, Json),
            TraceContext = System.Diagnostics.Activity.Current?.Id,
            OccurredAt = envelope.OccurredAt,
            PublishedAt = null,
        });
    }

    private static Payment ToDomain(PaymentEntity e) => new()
    {
        PaymentId = e.PaymentId,
        EndToEndId = e.EndToEndId,
        DebtorIban = e.DebtorIban,
        CreditorIban = e.CreditorIban,
        Amount = e.Amount,
        Currency = e.Currency,
        ValueDate = e.ValueDate,
        Status = Enum.Parse<PaymentStatus>(e.Status),
    };
}
