# Compliance Review Agent Specification

## Purpose

Performs a final, narrow policy-compliance check on every triage recommendation before it reaches a human, independent of the triage specialist's own quality critique, and fails closed if it cannot run.

## Requirements

### Requirement: Runs after triage and before human approval
The system SHALL run the compliance review check on every exception's recommendation after the triage specialist (and reconciliation specialist, when it ran) has finished, and before the human-approval decision point.

#### Scenario: Always runs
- **WHEN** a triage run reaches the point where triage (and reconciliation, if dispatched) has produced its output
- **THEN** compliance review runs on that output before human approval is presented

### Requirement: Flagged-jurisdiction escalation check
The system SHALL verify, for any payment whose debtor or creditor IBAN country is in the flagged-jurisdiction list, that the recommendation escalates the exception and that its rationale states the jurisdiction flag.

#### Scenario: Flagged jurisdiction with no escalation
- **WHEN** a payment's IBAN country is flagged and the recommendation does not escalate, or escalates but its rationale does not mention the jurisdiction flag
- **THEN** compliance review returns a result other than pass for that run

#### Scenario: Flagged jurisdiction, correctly escalated
- **WHEN** a payment's IBAN country is flagged and the recommendation escalates with a rationale that states the jurisdiction flag
- **THEN** compliance review returns pass for that check

### Requirement: Amount-limit policy check
The system SHALL verify that a recommendation for an AMOUNT_LIMIT exception, or any exception whose payment exceeds the configured amount limit, is consistent with the amount-limit policy.

#### Scenario: Over-limit payment not reflected in the recommendation
- **WHEN** a payment exceeds the configured amount limit and the recommendation does not reflect that in its action or rationale
- **THEN** compliance review returns a result other than pass for that run

### Requirement: Approval-not-skipped check
The system SHALL verify that nothing in a run's recommendation or state would cause the exception to be finalized without reaching the human-approval decision point.

#### Scenario: Attempted auto-finalization is caught
- **WHEN** a run's state would otherwise finalize an exception without a human decision having been recorded
- **THEN** compliance review returns a result other than pass for that run

### Requirement: Three-valued verdict, recommendation never rewritten
The system SHALL return one of pass, flags, or block for every run, and SHALL NOT modify the triage specialist's recommendation text, action, or citations.

#### Scenario: Verdict is one of the three values
- **WHEN** compliance review completes for any run
- **THEN** its result is exactly one of pass, flags, or block

#### Scenario: Recommendation is unchanged
- **WHEN** compliance review returns flags or block
- **THEN** the triage specialist's original recommendation text, action, and citations are unchanged afterward

### Requirement: Fails closed on error or timeout
The system SHALL treat a compliance-review timeout or error as equivalent to an escalation, rather than treating it as a pass.

#### Scenario: Service unreachable
- **WHEN** the compliance reviewer cannot be reached or does not respond within its configured timeout
- **THEN** the run is escalated for human review rather than proceeding as if compliance review had passed

### Requirement: Read-only
The system SHALL NOT write to any payment, ledger, exception, or approval record while performing compliance review.

#### Scenario: No write occurs
- **WHEN** compliance review runs for any exception
- **THEN** no payment, ledger, exception, or approval record is created, updated, or deleted as a result
