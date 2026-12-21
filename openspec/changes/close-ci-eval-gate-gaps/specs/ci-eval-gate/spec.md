# Spec Delta

## ADDED Requirements

### Requirement: Eval gate runs only for agent-relevant triggers
The pipeline SHALL run the `AgentTests` job's eval-gate step on every push to `master`, and on a pull request only when that pull request's changed files include `agents/**` or `pipelines/azure-pipelines.yml`, so a pull request unrelated to the agent or its pipeline wiring does not consume the configured model provider's quota.

#### Scenario: Push to master always runs the gate
- **WHEN** a commit is pushed to `master`
- **THEN** the `AgentTests` job's eval-gate step runs, regardless of which paths that push changed

#### Scenario: Pull request touching the agent runs the gate
- **WHEN** a pull request's changed files include at least one path under `agents/`
- **THEN** the `AgentTests` job's eval-gate step runs for that pull request

#### Scenario: Pull request touching only unrelated paths skips the gate
- **WHEN** a pull request's changed files include no path under `agents/` and do not include `pipelines/azure-pipelines.yml`
- **THEN** the `AgentTests` job's eval-gate step does not run for that pull request

#### Scenario: Pull request touching the pipeline definition runs the gate
- **WHEN** a pull request changes `pipelines/azure-pipelines.yml` but no path under `agents/`
- **THEN** the `AgentTests` job's eval-gate step runs for that pull request, since a pipeline-wiring change can itself alter how the gate runs

### Requirement: Eval gate publishes its report as a pipeline artifact
Every run of the eval-gate step, whether it passes or fails, SHALL publish the run's eval report as a named pipeline artifact, so the scores behind a pass or fail are inspectable from the pipeline run page without re-running the suite locally.

#### Scenario: Gate passes
- **WHEN** the eval-gate step completes with every threshold within bounds
- **THEN** the pipeline run has a published artifact containing that run's eval report (aggregates and per-case results)

#### Scenario: Gate fails
- **WHEN** the eval-gate step exits non-zero because a threshold was missed
- **THEN** the pipeline run still has a published artifact containing that run's eval report, so the regression can be inspected without a local re-run
