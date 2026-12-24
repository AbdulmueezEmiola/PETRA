# Spec Delta

<!--
  The "Eval gate runs only for agent-relevant triggers" requirement that
  originally lived here (trigger-level `pr: paths:` filtering) has been
  removed: `scope-pr-ci-to-security-buildtest` supersedes it with a
  step-level mechanism and adds the equivalent requirement as a MODIFIED
  requirement on the main `ci-eval-gate` spec's existing "Eval gate runs in
  the AgentTests job" requirement instead. Leaving both in place would have
  landed two conflicting descriptions of the same behavior in the main spec.
  See that change's proposal.md ("Why") and design.md (Risks/Trade-offs) for
  the reasoning, and tasks.md task group 5 for this reconciliation.
-->

## ADDED Requirements

### Requirement: Eval gate publishes its report as a pipeline artifact
Every run of the eval-gate step, whether it passes or fails, SHALL publish the run's eval report as a named pipeline artifact, so the scores behind a pass or fail are inspectable from the pipeline run page without re-running the suite locally.

#### Scenario: Gate passes
- **WHEN** the eval-gate step completes with every threshold within bounds
- **THEN** the pipeline run has a published artifact containing that run's eval report (aggregates and per-case results)

#### Scenario: Gate fails
- **WHEN** the eval-gate step exits non-zero because a threshold was missed
- **THEN** the pipeline run still has a published artifact containing that run's eval report, so the regression can be inspected without a local re-run
