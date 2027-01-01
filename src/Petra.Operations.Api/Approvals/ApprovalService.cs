using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Petra.Contracts.Events;
using Petra.Domain.Payments;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Persistence.Entities;

namespace Petra.Operations.Api.Approvals;

public sealed class ApprovalService(PetraDbContext db, TimeProvider clock) : IApprovalService
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public async Task<CreateApprovalRequestResult> CreateRequestAsync(
        Guid exceptionId, string requestedBy, CancellationToken ct)
    {
        // Fixed before the transaction so that a retry writes the same rows.
        var approvalRequestId = Guid.NewGuid();
        var requestedAt = clock.GetUtcNow();

        return await db.ExecuteInRetryableTransactionAsync(
            token => CreateRequestCoreAsync(approvalRequestId, requestedAt, exceptionId, requestedBy, token),
            shouldCommit: r => r.Outcome == ApprovalRequestOutcome.Created,
            wasCommitted: token => db.ApprovalRequests.AnyAsync(r => r.ApprovalRequestId == approvalRequestId, token),
            ct);
    }

    private async Task<CreateApprovalRequestResult> CreateRequestCoreAsync(
        Guid approvalRequestId, DateTimeOffset requestedAt,
        Guid exceptionId, string requestedBy, CancellationToken ct)
    {
        var exception = await db.Exceptions.SingleOrDefaultAsync(e => e.ExceptionId == exceptionId, ct);
        if (exception is null)
        {
            return new(ApprovalRequestOutcome.ExceptionNotFound);
        }

        var payment = await db.Payments.SingleOrDefaultAsync(p => p.PaymentId == exception.PaymentId, ct);
        if (payment is null)
        {
            return new(ApprovalRequestOutcome.ExceptionNotFound);
        }

        var paymentStatus = Enum.Parse<PaymentStatus>(payment.Status);
        if (!PaymentStateMachine.CanTransition(paymentStatus, PaymentStatus.AwaitingApproval))
        {
            return new(ApprovalRequestOutcome.NotAwaitingTriage,
                Detail: $"Payment is '{payment.Status}'; an approval request can only be opened while it is 'Exception'.");
        }

        if (await db.ApprovalRequests.AnyAsync(r => r.ExceptionId == exceptionId, ct))
        {
            return new(ApprovalRequestOutcome.AlreadyRequested,
                Detail: "This exception already has an approval request.");
        }

        var request = new ApprovalRequestEntity
        {
            ApprovalRequestId = approvalRequestId,
            ExceptionId = exceptionId,
            PaymentId = exception.PaymentId,
            RequestedBy = requestedBy,
            RequestedAt = requestedAt,
            Status = "Pending",
        };

        db.ApprovalRequests.Add(request);
        payment.Status = PaymentStatus.AwaitingApproval.ToString();

        await db.SaveChangesAsync(ct);

        return new(ApprovalRequestOutcome.Created, new ApprovalRequestCreated(
            request.ApprovalRequestId, exceptionId, request.PaymentId, request.Status, requestedBy, requestedAt));
    }

    public async Task<DecideApprovalResult> DecideAsync(
        Guid approvalRequestId, string decision, string? reason,
        string decidedBy, string idempotencyKey, CancellationToken ct)
    {
        // Fixed before the transaction so that a retry writes the same rows.
        // A fresh correlation id: this decision is a new originating request, not a
        // continuation of whatever upload batch first produced the exception. PaymentId
        // (already on the envelope) is what actually stitches one payment's full timeline
        // together across event types - see ExceptionTimelineService.
        var correlationId = Guid.NewGuid();
        var decidedAt = clock.GetUtcNow();

        try
        {
            return await db.ExecuteInRetryableTransactionAsync(
                token => DecideCoreAsync(
                    approvalRequestId, decision, reason, decidedBy, idempotencyKey, correlationId, decidedAt, token),
                shouldCommit: r => r.Outcome == ApprovalDecisionOutcome.Decided,
                wasCommitted: token => db.ApprovalRequests.AnyAsync(
                    r => r.ApprovalRequestId == approvalRequestId && r.IdempotencyKey == idempotencyKey, token),
                ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new(ApprovalDecisionOutcome.ConcurrentConflict);
        }
    }

    private async Task<DecideApprovalResult> DecideCoreAsync(
        Guid approvalRequestId, string decision, string? reason,
        string decidedBy, string idempotencyKey,
        Guid correlationId, DateTimeOffset decidedAt, CancellationToken ct)
    {
        var request = await db.ApprovalRequests.SingleOrDefaultAsync(r => r.ApprovalRequestId == approvalRequestId, ct);
        if (request is null)
        {
            return new(ApprovalDecisionOutcome.NotFound);
        }

        if (request.Status != "Pending")
        {
            return request.IdempotencyKey == idempotencyKey
                ? new(ApprovalDecisionOutcome.Replayed, ToDecided(request))
                : new(ApprovalDecisionOutcome.AlreadyDecided,
                    Detail: $"This approval request was already {request.Status.ToLowerInvariant()}.");
        }

        if (string.Equals(decidedBy, request.RequestedBy, StringComparison.Ordinal))
        {
            return new(ApprovalDecisionOutcome.SelfApproval);
        }

        var exception = await db.Exceptions.SingleOrDefaultAsync(e => e.ExceptionId == request.ExceptionId, ct);
        var payment = await db.Payments.SingleOrDefaultAsync(p => p.PaymentId == request.PaymentId, ct);
        if (exception is null || payment is null)
        {
            return new(ApprovalDecisionOutcome.NotFound);
        }

        var newStatus = decision == "Approve" ? "Approved" : "Rejected";
        var newPaymentStatus = decision == "Approve" ? PaymentStatus.Released : PaymentStatus.Rejected;

        request.Status = newStatus;
        request.DecidedBy = decidedBy;
        request.DecidedAt = decidedAt;
        request.Reason = reason;
        request.IdempotencyKey = idempotencyKey;

        payment.Status = newPaymentStatus.ToString();
        exception.Status = "Resolved";

        var eventId = EventIdDeriver.Derive(exception.ExceptionId, EventTypes.ExceptionResolved);
        var envelope = new EventEnvelope<ExceptionResolved>(
            EventId: eventId,
            Type: EventTypes.ExceptionResolved,
            Version: 1,
            OccurredAt: decidedAt,
            CorrelationId: correlationId,
            PaymentId: payment.PaymentId,
            Data: new ExceptionResolved(exception.ExceptionId, newStatus, decidedBy, reason));

        db.Outbox.Add(new OutboxEntity
        {
            EventId = eventId,
            Topic = EventTypes.ExceptionResolved,
            Key = payment.PaymentId.ToString(),
            Payload = JsonSerializer.Serialize(envelope, Json),
            TraceContext = System.Diagnostics.Activity.Current?.Id,
            OccurredAt = decidedAt,
            PublishedAt = null,
        });

        await db.SaveChangesAsync(ct);

        return new(ApprovalDecisionOutcome.Decided, ToDecided(request));
    }

    private static ApprovalDecided ToDecided(ApprovalRequestEntity r) =>
        new(r.ApprovalRequestId, r.ExceptionId, r.Status, r.DecidedBy, r.DecidedAt);

    public async Task<ApprovalRequestDetail?> GetByExceptionAsync(Guid exceptionId, CancellationToken ct)
    {
        var request = await db.ApprovalRequests
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.ExceptionId == exceptionId, ct);

        return request is null
            ? null
            : new ApprovalRequestDetail(
                request.ApprovalRequestId, request.ExceptionId, request.PaymentId, request.Status,
                request.RequestedBy, request.RequestedAt, request.DecidedBy, request.DecidedAt, request.Reason);
    }
}
