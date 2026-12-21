# Payment Reconciliation Agent Specification

## Purpose

Checks a RECON_MISMATCH or DUPLICATE exception's payment against expected and already-posted payment records, read-only, and reports what it found as a structured finding rather than a free-text guess.

## Requirements

### Requirement: Scope restricted to RECON_MISMATCH and DUPLICATE
The system SHALL run reconciliation checks only for exceptions whose rule code is RECON_MISMATCH or DUPLICATE.

#### Scenario: Out-of-scope rule code
- **WHEN** an exception's rule code is not RECON_MISMATCH or DUPLICATE
- **THEN** no reconciliation finding is produced for that exception

### Requirement: Exact-match check against ExpectedPayments
The system SHALL compare the exception's payment to ExpectedPayments by EndToEndId and report, when an exact EndToEndId match exists, whether the amount, currency, and client id agree.

#### Scenario: Missing expected entry
- **WHEN** no ExpectedPayments record shares the payment's EndToEndId
- **THEN** the finding reports a missing expected entry

#### Scenario: Amount or currency mismatch
- **WHEN** an ExpectedPayments record shares the payment's EndToEndId but its amount or currency differs from the payment's
- **THEN** the finding reports that specific mismatch (amount difference, currency difference, or both)

#### Scenario: Client mismatch
- **WHEN** an ExpectedPayments record shares the payment's EndToEndId but its client id differs from the exception's client
- **THEN** the finding reports a client id difference

### Requirement: Near-match search when there is no exact match
The system SHALL search for candidate near-matches when no ExpectedPayments record exactly matches the payment's EndToEndId, considering records for the same client and currency whose amount is within a small tolerance, and records whose EndToEndId is similar to the payment's.

#### Scenario: Near-match by amount tolerance
- **WHEN** no exact EndToEndId match exists but an ExpectedPayments record for the same client and currency has an amount within tolerance of the payment's amount
- **THEN** that record is reported as a near-match candidate

#### Scenario: Near-match by similar EndToEndId
- **WHEN** no exact EndToEndId match exists but an ExpectedPayments record has an EndToEndId similar to the payment's (a likely data-entry typo)
- **THEN** that record is reported as a near-match candidate

#### Scenario: No candidates found
- **WHEN** no exact or near-match ExpectedPayments record exists
- **THEN** the finding reports no match and no candidates, rather than fabricating one

### Requirement: Posting-status check
The system SHALL check the exception's payment and its ledger entries for whether the payment has already been posted to core banking, or posted more than once.

#### Scenario: Already posted
- **WHEN** the payment's ledger entries show it was already posted to core banking
- **THEN** the finding reports the payment as already posted

#### Scenario: Posted twice
- **WHEN** the payment has more than one posting-type ledger entry
- **THEN** the finding reports a duplicate posting

### Requirement: Structured finding output
The system SHALL emit a structured finding for every reconciliation run, containing a match status, any candidate matches, a proposed correction when one can be determined, and the evidence ids the finding is based on.

#### Scenario: Finding is structured, not free text
- **WHEN** reconciliation completes for an exception
- **THEN** the finding includes a match status, a list of candidates (possibly empty), a proposed correction or none, and the ids of the records used as evidence

### Requirement: Read-only and no IBAN comparison
The system SHALL NOT modify any payment, ledger, or expected-payment record while reconciling, and SHALL NOT compare IBANs between the payment and ExpectedPayments records.

#### Scenario: No write occurs
- **WHEN** reconciliation runs for any exception
- **THEN** no payment, ledger, or expected-payment record is created, updated, or deleted as a result

#### Scenario: IBAN is not part of the comparison
- **WHEN** reconciliation compares a payment to ExpectedPayments records
- **THEN** IBAN values are never part of that comparison
