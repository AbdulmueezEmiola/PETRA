# ADR 0004: Idempotent event processing

## Context

The system is at-least-once by design (ADR 0003: transactional outbox). An
event can be delivered twice for several reasons: the outbox publisher can
re-publish after a crash between publish and mark-published; a Kafka consumer
can re-deliver after a rebalance or a commit failure; a replay tool can
re-process a topic for recovery.

Idempotency is therefore not an optimization; it is a correctness
requirement. Money records must not double-count, and exceptions must not
duplicate.

## Decision

Use three layers of defense, each catching what the previous can miss.

1. **Inbox (primary, fast path).** Each consumer inserts
   `(Consumer, EventId)` into an `Inbox` table before doing any work.
   The primary key on `(Consumer, EventId)` makes a duplicate insert fail.
   On constraint violation, the consumer skips the event (already processed).
   The Inbox insert is part of the same transaction as the work, so a crash
   mid-work rolls back both — the event is redelivered and processed once.

2. **Unique constraints (correctness backstop).** The domain tables carry
   constraints that make a duplicate write fail at the database, not silently
   succeed: `Exceptions` has `UNIQUE(PaymentId, RuleCode)`; `LedgerEntries`
   is insert-only; the payment status transition is guarded by `RowVersion`.
   If the Inbox check is bypassed (a bug, a manual operation, a future
   consumer that forgets it), the constraint still prevents duplication.

3. **Deterministic event IDs (replay produces no new events).** When a
   consumer writes an outbox row, the `EventId` is derived from
   `(paymentId, eventType)` — a stable Guid from a hash — not
   `Guid.NewGuid()`. A replay that somehow writes a second outbox row
   produces the _same_ event ID, so the downstream consumer's Inbox treats
   it as a duplicate. This closes the loop: the Inbox prevents the work,
   the constraints prevent the data, and the deterministic ID prevents the
   downstream event.

## Consequences

- Every consumer must implement the Inbox check. This is a cross-cutting
  requirement, not optional.
- Every outbox write must derive its event ID deterministically. A random
  ID is a latent bug: it works until a replay, then duplicates the event
  downstream. The derivation lives in one place (a helper) so it cannot
  be forgotten.
- The `Inbox` table grows without bound; a retention job (delete rows older
  than the topic's retention) is a Sprint 6 concern.
- Deterministic event IDs mean the ID is not a random identifier. It is
  guessable from `(paymentId, eventType)`. Acceptable: event IDs are not
  secrets, and the payment ID is already internal.
- The exit check "replay changes nothing" is tested by replaying the
  `payment.received` event and asserting the ledger has one entry, the
  exceptions table has two rows, and the outbox has not grown.

## Alternatives considered

- **Exactly-once delivery (Kafka transactions).** Kafka supports transactional
  producers and consumers, but the transaction spans only Kafka, not SQL. The
  work here is a SQL write plus a Kafka publish; a Kafka transaction cannot
  make the SQL write and the publish atomic. Exactly-once across both would
  require a distributed transaction, which is worse than the outbox + Inbox
  combination for this system.
- **Idempotency key on the HTTP layer only.** This handles duplicate uploads
  (the 409 path) but not duplicate event delivery. The event is the unit of
  at-least-once delivery, so idempotency must be at the event layer.
- **Deduplicate in the projection only.** Cosmos and Redis projections can be
  made idempotent (keyed by eventId), but the _ledger_ and _exceptions_ are
  the money records; deduplicating only the projections leaves the source of
  truth vulnerable. The defense must be at the source.
