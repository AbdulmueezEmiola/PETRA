# Spec Delta

## Purpose

Defines how a platform change goes from a commit to Azure: previewed, approved by a person, deployed in a safe order and checked.

## ADDED Requirements

### Requirement: Deployment needs manual approval
The pipeline SHALL NOT change the Azure platform until an authorised person approves that run.

#### Scenario: Awaiting approval
- **WHEN** a push to `master` has published its images and previewed the platform changes
- **THEN** the run waits, and nothing in Azure changes

#### Scenario: Approval given
- **WHEN** the approver approves the run
- **THEN** that commit's images and templates are deployed

#### Scenario: Approval rejected or expired
- **WHEN** the approver rejects the run or does not respond in time
- **THEN** nothing in Azure changes, and the GitOps update for kind is unaffected

### Requirement: The approver sees a preview
The pipeline SHALL show the resource changes a deployment would make before asking for approval.

#### Scenario: Reviewing a change
- **WHEN** a run is waiting for approval
- **THEN** its what-if output lists the resources that would be created, changed or deleted

### Requirement: Pull requests cannot change Azure
The credentials available to a pull request build SHALL NOT permit creating, changing or deleting Azure resources.

#### Scenario: Pull request edits the pipeline
- **WHEN** a pull request changes the pipeline to attempt a deployment
- **THEN** the attempt is refused

#### Scenario: Preview identity after setup
- **WHEN** the role assignments of the preview identity are listed after the service connections have been created
- **THEN** they are only the read role and the what-if role, with no Contributor role left by Azure DevOps

### Requirement: Deployment follows a safe order
The pipeline SHALL migrate the database before starting applications that depend on it.

#### Scenario: Fresh deployment
- **WHEN** a deployment runs against an empty resource group
- **THEN** infrastructure is created, the schema and permissions are applied, and only then do the applications start

#### Scenario: Migration fails
- **WHEN** the database migration fails
- **THEN** the pipeline stops and does not deploy new application versions

#### Scenario: Infrastructure only
- **WHEN** a run is started with the infrastructure-only option
- **THEN** it stops with an empty database and no applications deployed

### Requirement: Every deployment is checked
The pipeline SHALL exercise the full payment flow after a deployment and fail the run if it does not complete.

#### Scenario: Flow completes
- **WHEN** the deployed platform handles the check's payment from upload to finalized triage
- **THEN** the run succeeds

#### Scenario: Flow breaks
- **WHEN** any step does not complete within its time limit
- **THEN** the run fails and its log names that step

#### Scenario: Model provider is rate-limited
- **WHEN** the check fails because the model provider refused calls for quota reasons
- **THEN** the log identifies the rate limit as the cause

### Requirement: No long-lived Azure credentials in the pipeline
The pipeline SHALL authenticate to Azure through federated identities.

#### Scenario: Inspecting pipeline secrets
- **WHEN** the pipeline's variables and service connections are inspected
- **THEN** none contains an Azure password or client secret

### Requirement: The pipeline can run without Azure
The pipeline SHALL provide a switch that turns off every stage that uses the Azure platform, with those stages on by default.

#### Scenario: Default
- **WHEN** the switch has not been changed
- **THEN** the preview and deployment stages run as their triggers allow

#### Scenario: Azure switched off
- **WHEN** the switch is off and a commit is pushed to `master`
- **THEN** nothing contacts the Azure platform, no approval is requested, and images and the kind deployment are still updated

### Requirement: Image publishing can continue without signing
The pipeline SHALL provide a switch that disables image signing, enabled for signing by default.

#### Scenario: Default
- **WHEN** the switch has not been changed
- **THEN** every pushed image is signed, and a signing failure fails the run

#### Scenario: Signing switched off
- **WHEN** signing is switched off
- **THEN** images are built, scanned and pushed unsigned, and the run shows a warning
