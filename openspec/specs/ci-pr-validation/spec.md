# CI PR Validation Specification

## Purpose

Defines which stages of `pipelines/azure-pipelines.yml` run for a pull-request-triggered build, as distinct from a push-to-`master` build, so PR validation gives real test/security coverage without running stages that only make sense after a merge.

## Requirements

### Requirement: Security and BuildAndTest run for every pull request
The pipeline SHALL run the `Security` and `BuildAndTest` stages for every pull request targeting `master`, regardless of which paths that pull request changes.

#### Scenario: Pull request touching only unrelated paths still runs these stages
- **WHEN** a pull request's changed files include no path under `agents/` and do not include `pipelines/azure-pipelines.yml`
- **THEN** the `Security` stage (gitleaks, Semgrep) and the `BuildAndTest` stage's `DotNet` job and `AgentTests` job's pytest steps still run for that pull request

#### Scenario: Pull request touching the agent runs these stages
- **WHEN** a pull request's changed files include a path under `agents/`
- **THEN** the `Security` and `BuildAndTest` stages run for that pull request, the same as any other pull request

### Requirement: JenkinsContractGate, BuildAndPushImages, and UpdateGitOps do not run for a pull request
The pipeline SHALL NOT run the `JenkinsContractGate`, `BuildAndPushImages`, or `UpdateGitOps` stages for a pull-request-triggered build; these stages SHALL run only for a push to `master`.

#### Scenario: Pull request build does not wait on Jenkins
- **WHEN** a pull request's build reaches the end of the `BuildAndTest` stage
- **THEN** the `JenkinsContractGate` stage does not run, and the build does not poll GitHub for a Jenkins-posted commit status

#### Scenario: Pull request build does not push images or update GitOps
- **WHEN** a pull request's build reaches the end of the `BuildAndTest` stage
- **THEN** the `BuildAndPushImages` and `UpdateGitOps` stages do not run

### Requirement: A push to master runs the full pipeline unconditionally
The pipeline SHALL run all five stages (`Security`, `BuildAndTest`, `JenkinsContractGate`, `BuildAndPushImages`, `UpdateGitOps`) for a push to `master`, regardless of which paths that push changed.

#### Scenario: Push to master runs every stage
- **WHEN** a commit is pushed to `master`
- **THEN** `Security`, `BuildAndTest`, `JenkinsContractGate`, `BuildAndPushImages`, and `UpdateGitOps` all run, subject only to each stage's own pass/fail dependency on the one before it
