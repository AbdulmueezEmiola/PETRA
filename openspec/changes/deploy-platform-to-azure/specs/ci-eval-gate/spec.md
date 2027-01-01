# Spec Delta

## MODIFIED Requirements

### Requirement: Eval gate runs in the AgentTests job
The pipeline SHALL run the agent's eval-quality gate as a step in the `AgentTests` job, after the existing agent pytest step, on every push to `master`, and on a pull request only when a changed-paths check run earlier in the same job determines that pull request's diff includes `agents/**` or `pipelines/azure-pipelines.yml`. The gate SHALL be on by default, and SHALL be skipped only when the `evalGate` pipeline variable is `false`.

#### Scenario: Eval gate step runs after pytest
- **WHEN** the `AgentTests` job runs and the eval-gate step's condition is met
- **THEN** the agent's pytest smoke tests run first, and the eval-quality gate runs afterward in the same job

#### Scenario: Push to master always runs the gate
- **WHEN** a commit is pushed to `master` and the gate has not been switched off
- **THEN** the `AgentTests` job's eval-gate step runs, regardless of which paths that push changed

#### Scenario: Pull request touching the agent runs the gate
- **WHEN** a pull request's diff, as determined by a changed-paths-detection step in the `AgentTests` job, includes at least one path under `agents/`
- **THEN** the eval-gate step runs for that pull request

#### Scenario: Pull request touching only unrelated paths skips the gate
- **WHEN** a pull request's diff includes no path under `agents/` and does not include `pipelines/azure-pipelines.yml`
- **THEN** the `AgentTests` job's pytest steps still run, but the eval-gate step does not run for that pull request

#### Scenario: Pull request touching the pipeline definition runs the gate
- **WHEN** a pull request changes `pipelines/azure-pipelines.yml` but no path under `agents/`
- **THEN** the eval-gate step runs for that pull request, since a pipeline-wiring change can itself alter how the gate runs

#### Scenario: Gate switched off
- **WHEN** a run starts with `evalGate` set to `false`
- **THEN** the eval-gate step does not run, pytest still does, the run shows a warning that the agent's quality was not checked, and the published report contains only a note saying so

## ADDED Requirements

### Requirement: An exhausted model quota is reported as inconclusive
The eval gate SHALL stop when the model provider keeps refusing calls for quota reasons after retries, and SHALL report the run as inconclusive instead of as a quality regression.

#### Scenario: Quota runs out during a run
- **WHEN** a rate-limit error remains after the provider's own retries
- **THEN** the gate stops without running the remaining cases, prints that it is inconclusive, and exits with a code different from a missed threshold

#### Scenario: Inconclusive run blocks the pipeline
- **WHEN** the gate is inconclusive
- **THEN** the `AgentTests` job fails and no later stage runs, because the agent's quality was not shown to be acceptable

#### Scenario: Inconclusive report
- **WHEN** the gate is inconclusive
- **THEN** its report is still written, marked as inconclusive
