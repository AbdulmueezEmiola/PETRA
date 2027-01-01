# Spec Delta

## Purpose

Defines how PETRA's existing data moves from the kind environment to Azure without loss, and how to return to kind if the move fails.

## ADDED Requirements

### Requirement: Existing data is preserved
The migration SHALL carry over all payment files, payments, ledger entries, exceptions, approvals, audit events and archived original files.

#### Scenario: Comparing both sides
- **WHEN** the data move finishes
- **THEN** each SQL table, the audit events and the archived files have matching counts in both environments

#### Scenario: Opening migrated records
- **WHEN** an exception raised on kind is opened on Azure
- **THEN** its details and full timeline are shown

#### Scenario: Archived file addresses
- **WHEN** a migrated payment file's stored archive address is followed by an authorised identity
- **THEN** it returns the original file from Azure storage

### Requirement: No event is in flight during the move
The migration SHALL export data only after uploads have stopped and all published events have been processed.

#### Scenario: Events still pending
- **WHEN** unpublished events or consumer lag remain
- **THEN** the runbook's checks show this and the export does not start

#### Scenario: Paused triage runs
- **WHEN** triage runs are paused at the time of the move
- **THEN** they are decided first, or listed and started again on Azure

### Requirement: Data copy steps can be repeated
The audit event and archived file copies SHALL be safe to run more than once.

#### Scenario: Copy interrupted
- **WHEN** a copy stops partway and is run again
- **THEN** it completes without creating duplicates

### Requirement: Rollback to kind is possible
The kind environment SHALL remain able to resume service until Azure accepts new uploads.

#### Scenario: Failed check
- **WHEN** a check fails before Azure accepts new uploads
- **THEN** kind can be started again with all its data

#### Scenario: Point of no return
- **WHEN** the operator is about to open Azure for new uploads
- **THEN** the runbook states that rolling back afterwards loses newer data

### Requirement: The migration is recorded
The runbook SHALL include a dated record of an actual migration run.

#### Scenario: Reading the record
- **WHEN** a reader opens the runbook after the migration
- **THEN** it shows the steps run, their durations, the counts compared, and any problems and fixes
