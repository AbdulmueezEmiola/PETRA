# Triage Decision Visibility Specification

## Purpose

Ensures the human reviewing or auditing a triage case can see every specialist's finding - not just the original triage recommendation - so the supervisor architecture's reconciliation and compliance-review specialists actually inform the decision they exist to support.

## Requirements

### Requirement: Paused triage decisions expose every specialist's finding
When a triage run is paused for human approval, the system SHALL include the reconciliation specialist's finding and the compliance-review specialist's verdict and flags in the data the Operator/Approver can see, alongside the original triage recommendation and citations.

#### Scenario: A paused case has both a reconciliation finding and a compliance verdict
- **WHEN** a triage run pauses for human approval and the supervisor ran both the reconciliation and compliance-review specialists
- **THEN** the reconciliation finding and the compliance verdict (with any flags) are both visible to the person deciding, not just the triage recommendation

#### Scenario: A paused case has no reconciliation finding
- **WHEN** a triage run pauses for human approval and the exception's rule code did not trigger the reconciliation specialist (so it has no finding to report)
- **THEN** the absence of a reconciliation finding is shown as such, not as an error or a missing section

#### Scenario: A paused case has a clean compliance verdict with no flags
- **WHEN** the compliance-review specialist returns a pass verdict with no flags
- **THEN** the clean verdict is shown, and no flag list is rendered

### Requirement: Specialist findings never gate the human decision
Surfacing a specialist's finding, including a "block" compliance verdict, SHALL NOT disable, hide, or auto-select the Approve or Reject action - the decision remains entirely the human's to make, informed by but never constrained by any specialist's output.

#### Scenario: Compliance verdict is "block"
- **WHEN** the compliance-review specialist returns a "block" verdict with one or more flags
- **THEN** the verdict and its flags are shown prominently to the person deciding, and both Approve and Reject remain available and clickable exactly as they would for a "pass" verdict

### Requirement: Finalized triage records retain every specialist's finding
Once a triage run is finalized (the human has decided and the run has resumed to completion), the system SHALL continue to expose the reconciliation finding and the compliance verdict/flags from that run, not only the final decision and the original recommendation.

#### Scenario: Reviewing a finalized case
- **WHEN** a triage run has reached its finalized state after a human decision
- **THEN** the reconciliation finding and compliance verdict/flags computed during that run are still retrievable and visible, in addition to the final status and the original recommendation
