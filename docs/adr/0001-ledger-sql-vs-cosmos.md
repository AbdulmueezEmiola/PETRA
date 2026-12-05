# ADR 0001: Ledger in Azure SQL, audit timeline in Cosmos DB

## Context

PETRA stores money records (payments, ledger entries) and an append-only
audit trail (every state transition, read by payment). These have different
access patterns and different correctness requirements.

## Decision

- Ledger and current state: Azure SQL. Transactions and unique constraints
  protect money records (e.g. duplicate payment detection, ledger
  insert-only, one exception per rule per payment).
- Audit trail and timeline: Cosmos DB, partition key `/paymentId`.
  Append-only documents, read by payment.

## Consequences

- Two stores, two consistency models. The SQL ledger is the source of truth;
  the Cosmos timeline is a projection that can be rebuilt from events.
- Cross-store consistency is eventual. The timeline may lag the ledger by
  one event, which is acceptable for an audit view but not for the ledger.
- Local development: SQL Server container; Cosmos via in-memory repository
  locally and the cloud service in Sprint 6 (the Linux emulator is
  unreliable on Apple Silicon).
- Interview answer: "Money records need constraints; audit is append-only,
  read by payment." This is the brief's stated rationale.
