# CI Eval Gate Specification

## Purpose

Runs the AI triage agent's eval suite as part of CI on every push to `master`, and blocks the rest of the pipeline from proceeding when the agent's measured quality regresses below its thresholds.

## Requirements

### Requirement: Eval gate runs in the AgentTests job
The pipeline SHALL run the agent's eval-quality gate as a step in the `AgentTests` job, after the existing agent pytest step, on every push to `master`, and on a pull request only when a changed-paths check run earlier in the same job determines that pull request's diff includes `agents/**` or `pipelines/azure-pipelines.yml`.

#### Scenario: Eval gate step runs after pytest
- **WHEN** the `AgentTests` job runs and the eval-gate step's condition is met
- **THEN** the agent's pytest smoke tests run first, and the eval-quality gate runs afterward in the same job

#### Scenario: Push to master always runs the gate
- **WHEN** a commit is pushed to `master`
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

### Requirement: Eval gate failure blocks downstream stages
The pipeline SHALL fail the `AgentTests` job when the eval-quality gate exits non-zero, and SHALL NOT proceed to the `JenkinsContractGate`, `BuildAndPushImages`, or `UpdateGitOps` stages when `AgentTests` has failed.

#### Scenario: A quality threshold regresses
- **WHEN** the eval-quality gate measures accuracy, citation groundedness, injection resistance, or confident-wrong rate outside its configured thresholds
- **THEN** the gate exits non-zero, the `AgentTests` job is reported as failed, and no later stage runs

#### Scenario: All thresholds pass
- **WHEN** the eval-quality gate measures every threshold within bounds
- **THEN** the gate exits zero, the `AgentTests` job succeeds, and the pipeline proceeds to the next stage as it would for a passing test job today

### Requirement: Each gate run uses exactly one model provider
The pipeline SHALL run the eval gate against a single model provider per run, with no automatic fallback to a secondary provider, so a run's measured quality is always attributable to one named model.

#### Scenario: Provider call fails mid-run
- **WHEN** a model call within the eval gate's run errors or times out and the provider's own retry behavior (e.g. Gemini's backoff on 429/500/503) does not recover it
- **THEN** the gate run fails as a whole rather than continuing on a different provider

### Requirement: Eval gate's model provider is configurable without editing pipeline steps
The pipeline SHALL select which model provider the eval gate runs against via a single pipeline variable, defaulting to `gemini`, so switching providers does not require restructuring the `AgentTests` job's steps.

#### Scenario: Default run uses Gemini
- **WHEN** the pipeline's provider variable is unset or left at its default
- **THEN** the eval gate runs against the Gemini provider

#### Scenario: Provider variable changed to Anthropic
- **WHEN** an operator sets the pipeline's provider variable to `anthropic`
- **THEN** the eval gate runs against the Anthropic provider on the next run, with no other change to the pipeline definition

### Requirement: Required secrets are documented per provider
The pipeline SHALL require a `GEMINI_API_KEY` secret pipeline variable to run the eval gate with the default provider, and the project's pipeline documentation SHALL state which additional secret (`ANTHROPIC_API_KEY`) and cost tradeoff apply when the provider variable is switched to `anthropic`.

#### Scenario: Gemini secret missing
- **WHEN** the `AgentTests` job runs with the provider variable at its default and no `GEMINI_API_KEY` secret configured
- **THEN** the eval gate step fails because the provider cannot authenticate

#### Scenario: Documentation reflects the provider switch
- **WHEN** an operator reads the pipeline setup documentation to switch the provider variable to `anthropic`
- **THEN** the documentation states that an `ANTHROPIC_API_KEY` secret must also be added and that doing so incurs a real per-run cost, unlike the Gemini default
