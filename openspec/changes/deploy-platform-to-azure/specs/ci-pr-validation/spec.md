# Spec Delta

## RENAMED Requirements

- FROM: `### Requirement: A push to master runs the full pipeline unconditionally`
- TO: `### Requirement: A push to master runs the full pipeline`

## MODIFIED Requirements

### Requirement: JenkinsContractGate, BuildAndPushImages, and UpdateGitOps do not run for a pull request
The pipeline SHALL NOT run the `JenkinsContractGate`, `BuildAndPushImages`, `UpdateGitOps`, `WhatIfAzure`, or `DeployAzure` stages for a pull-request-triggered build; these stages SHALL run only for a push to `master`.

#### Scenario: Pull request build does not wait on Jenkins
- **WHEN** a pull request's build reaches the end of the `BuildAndTest` stage
- **THEN** the `JenkinsContractGate` stage does not run, and the build does not poll GitHub for a Jenkins-posted commit status

#### Scenario: Pull request build does not push images or update GitOps
- **WHEN** a pull request's build reaches the end of the `BuildAndTest` stage
- **THEN** the `BuildAndPushImages` and `UpdateGitOps` stages do not run

#### Scenario: Pull request build does not deploy to Azure
- **WHEN** a pull request's build reaches the end of the `BuildAndTest` stage
- **THEN** the `DeployAzure` stage does not run and no deployment approval is requested

### Requirement: A push to master runs the full pipeline
The pipeline SHALL run `Security`, `BuildAndTest`, `JenkinsContractGate`, `BuildAndPushImages`, `UpdateGitOps`, and `WhatIfAzure` for a push to `master`, regardless of which paths that push changed, and SHALL then offer `DeployAzure` for manual approval. The Azure stages SHALL be skipped only when the `deployAzure` pipeline variable is `false`.

#### Scenario: Push to master runs every stage
- **WHEN** a commit is pushed to `master` and the Azure stages have not been switched off
- **THEN** `Security`, `BuildAndTest`, `JenkinsContractGate`, `BuildAndPushImages`, `UpdateGitOps`, and `WhatIfAzure` all run, subject only to each stage's own pass/fail dependency on the one before it

#### Scenario: Azure deployment waits for approval
- **WHEN** the `WhatIfAzure` stage succeeds for a push to `master`
- **THEN** `DeployAzure` waits for approval, and `UpdateGitOps` does not wait for it

#### Scenario: Azure stages switched off
- **WHEN** a commit is pushed to `master` with `deployAzure` set to `false`
- **THEN** `WhatIfAzure` and `DeployAzure` are skipped, and every other stage runs as usual

## ADDED Requirements

### Requirement: Platform template changes are previewed on pull requests
The pipeline SHALL run a what-if preview for a pull request that changes the Azure platform templates, unless the `deployAzure` pipeline variable is `false`.

#### Scenario: Pull request changes a platform template
- **WHEN** a pull request changes a file under `deploy/bicep/platform/` and the Azure stages have not been switched off
- **THEN** its build validates the templates and shows the what-if result

#### Scenario: Pull request changes nothing in the platform
- **WHEN** a pull request changes no file under `deploy/bicep/platform/`
- **THEN** no what-if preview runs and no Azure credentials are used
