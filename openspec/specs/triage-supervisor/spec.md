# Triage Supervisor Specification

## Purpose

Orchestrates every exception's multi-agent triage run so that triage, reconciliation (when applicable), and compliance review all complete before exactly one human decision point is reached.

## Requirements

### Requirement: Single human-approval gate
The system SHALL present exactly one human-approval decision point per triage run, after every applicable specialist has completed, regardless of how many specialists ran.

#### Scenario: Reconciliation did not run
- **WHEN** an exception's rule code is not RECON_MISMATCH or DUPLICATE
- **THEN** the run reaches human approval directly after triage and compliance review, having invoked reconciliation zero times

#### Scenario: Reconciliation did run
- **WHEN** an exception's rule code is RECON_MISMATCH or DUPLICATE
- **THEN** the run reaches human approval only after both triage and reconciliation have completed and compliance review has run

### Requirement: Conditional reconciliation dispatch
The system SHALL dispatch the reconciliation specialist, running alongside the triage specialist, only when the exception's rule code is RECON_MISMATCH or DUPLICATE.

#### Scenario: Non-reconciliation rule code
- **WHEN** the exception's rule code is IBAN_CHECKSUM, VALUE_DATE, AMOUNT_LIMIT, or CURRENCY
- **THEN** the reconciliation specialist does not run for that exception

### Requirement: Compliance review runs before human approval
The system SHALL send every run to the compliance reviewer specialist after triage (and reconciliation, when it ran) and before the human-approval decision point.

#### Scenario: Compliance review always runs
- **WHEN** a triage run reaches the point where the triage specialist (and reconciliation, if dispatched) has finished
- **THEN** the compliance reviewer specialist runs before human approval is presented

### Requirement: Triage specialist's own decision is unaffected by the split
The system SHALL preserve the triage specialist's existing severity, recommendation, citation-verification, and critique behavior unchanged when it is reached through the supervisor.

#### Scenario: Equivalent outcome for an existing eval case
- **WHEN** one of the project's existing (pre-change) evaluation cases is run through the supervisor-orchestrated flow
- **THEN** the triage specialist's severity, recommendation action, and verified citations for that case match what the single-graph flow produced before this change

### Requirement: Compliance verdict reaches the human unaltered
The system SHALL surface the compliance reviewer's verdict (pass, flags, or block) and any flags to the human at the approval decision point, without altering the triage specialist's recommendation text.

#### Scenario: Blocked run still reaches a human
- **WHEN** the compliance reviewer returns block for a run
- **THEN** the run still reaches the human-approval decision point, presented with the block verdict and the reason, rather than being auto-rejected or silently dropped

### Requirement: Failure of a specialist never bypasses human approval
The system SHALL still reach the human-approval decision point for a run even when the compliance reviewer specialist cannot be reached, with the run escalated rather than finalized without a decision.

#### Scenario: Compliance service unreachable
- **WHEN** the compliance reviewer service times out or errors for a run
- **THEN** the run is escalated and still reaches human approval, rather than finalizing without a human decision or retrying indefinitely
