# Compliance Reviewer CI Tests Specification

## Purpose

Ensures the compliance-reviewer service's own test suite runs automatically on every push, so a regression in it is caught in CI the same way a regression in any other PETRA service already is.

## Requirements

### Requirement: Compliance-reviewer tests run in CI on every push
The CI pipeline SHALL install and run `agents/compliance_reviewer`'s own test suite as part of the pipeline's build-and-test stage, independently of and in addition to `agents/petra_assistant`'s own test suite.

#### Scenario: Compliance-reviewer tests pass
- **WHEN** a commit is pushed and the pipeline's build-and-test stage runs
- **THEN** `agents/compliance_reviewer`'s test suite is installed and executed, and the stage records its result alongside the other test results in that stage

#### Scenario: Compliance-reviewer tests fail
- **WHEN** a test in `agents/compliance_reviewer`'s suite fails
- **THEN** the pipeline stage containing it fails, and every downstream stage that depends on it is blocked, the same way a failing `agents/petra_assistant` test or `dotnet test` run already blocks the pipeline

### Requirement: Compliance-reviewer's isolated environment does not corrupt the agent's environment
Running `agents/compliance_reviewer`'s tests in the same CI job as `agents/petra_assistant`'s tests SHALL NOT share, reuse, or corrupt either project's Python virtual environment.

#### Scenario: Both test suites run in the same job
- **WHEN** the build-and-test stage runs both `agents/`'s and `agents/compliance_reviewer`'s test suites in the same job
- **THEN** each suite installs and runs against its own project's dependencies, and neither suite's results are affected by the other's environment
