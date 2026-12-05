# ADR 0003: Transactional outbox for reliable publishing

## Context

When ingestion accepts a file, it must (a) persist the file, payments, and
status in SQL, and (b) publish `payment.received` to Kafka. Saving and
publishing cannot share a transaction: SQL and Kafka are separate systems.
If the process crashes between commit and publish, the event is lost and
downstream never processes the payment.

## Decision

Write an outbox row in the **same SQL transaction** as the state change.
A background publisher polls unpublished rows, publishes them to Kafka,
and marks them published. If the publisher crashes, rows remain unpublished
and are picked up on restart.

## Consequences

- At-least-once delivery. Consumers must be idempotent; the Inbox table
  (keyed by `eventId`) makes a duplicate delivery a no-op.
- The outbox row carries the W3C trace context, so the distributed trace
  survives the publisher. Without this, the trace breaks at the publisher
  (the brief calls this out).
- Extra table and a publisher loop. Worth it: the alternative (publish
  inside the transaction, or publish-then-commit) loses events on crash.
- Interview answer: "Saving and publishing cannot share a transaction, so
  the event is written with the state and drained by a publisher."
