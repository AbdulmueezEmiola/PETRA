# Spec Delta

## Purpose

Keeps the Azure platform's cost bounded by making it easy to remove after each session and to build again later.

## ADDED Requirements

### Requirement: Teardown removes running platform resources
The teardown SHALL delete every resource in the platform resource group, keeping the group itself, the signing vault and the pipeline's identities.

#### Scenario: After teardown
- **WHEN** the teardown finishes
- **THEN** the platform group is empty, the signing vault and pipeline identities still exist, and the platform vault remains only in its soft-deleted state

#### Scenario: Resources Azure added
- **WHEN** the group contains resources that Azure created itself, including ones with spaces in their names
- **THEN** the teardown deletes them too

#### Scenario: Slow deletion
- **WHEN** some resources take time to delete
- **THEN** the teardown reports success only once the group is empty and the Container Apps environment is gone

### Requirement: Teardown guards against mistakes
The teardown SHALL show its target and require confirmation before deleting anything.

#### Scenario: Confirmation declined
- **WHEN** the user does not confirm
- **THEN** nothing is deleted

#### Scenario: Wrong target
- **WHEN** the target is not the platform resource group
- **THEN** the teardown refuses to run

### Requirement: The platform can be rebuilt immediately
A deployment SHALL succeed straight after a teardown, without waiting for deleted names to become available.

#### Scenario: Rebuild
- **WHEN** a deployment is approved right after a teardown
- **THEN** it completes and passes its check

#### Scenario: Repeated deployment without teardown
- **WHEN** two deployments run with no teardown between them
- **THEN** the second updates the existing resources and creates no duplicates

### Requirement: Spending triggers an alert
The platform SHALL notify the owner by email when spending passes set shares of its budget, where the subscription supports budgets.

#### Scenario: Threshold passed
- **WHEN** platform spending passes an alert threshold
- **THEN** the owner receives an email

#### Scenario: Budgets unsupported
- **WHEN** the subscription rejects budgets
- **THEN** the platform can be deployed without one, and the runbook describes the manual cost check
