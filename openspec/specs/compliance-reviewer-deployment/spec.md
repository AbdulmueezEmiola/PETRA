# Compliance Reviewer Deployment Specification

## Purpose

Gives the compliance-reviewer service a real path into the same container-image and GitOps deployment loop every other PETRA service already has, so it runs in the deployed system instead of only on a developer's own machine.

## Requirements

### Requirement: Compliance-reviewer has a built, scanned container image
The CI pipeline SHALL build a container image for `agents/compliance_reviewer`, scan it for vulnerabilities, and push it to the same container registry as every other PETRA service image, on the same branch condition as the existing image-build stage.

#### Scenario: Pipeline reaches the image-build stage
- **WHEN** the pipeline's image-build-and-push stage runs on the master branch
- **THEN** a `compliance-reviewer` image is built from the current commit, scanned for CRITICAL vulnerabilities the same way the other service images are, and pushed to the registry tagged with the commit SHA

#### Scenario: Vulnerability scan fails
- **WHEN** the built `compliance-reviewer` image has an unfixed CRITICAL vulnerability
- **THEN** the image is not pushed and the stage fails, the same way a scan failure on any other service's image already fails the stage

### Requirement: Compliance-reviewer is deployed through the GitOps loop
The compliance-reviewer service SHALL be deployed to the Kubernetes target through the same commit-to-manifest-to-sync GitOps loop as every other PETRA service: a pipeline run that builds and pushes its image SHALL result in its deployed image tag being updated via the same automated manifest update the other services already go through, which Argo CD then syncs.

#### Scenario: A new image tag is pushed
- **WHEN** the pipeline successfully builds and pushes a new `compliance-reviewer` image
- **THEN** the manifest(s) that declare the compliance-reviewer deployment's image tag are updated in the same automated commit as the other services' tag bumps, and Argo CD syncs the change to the running cluster without manual intervention

#### Scenario: The compliance-reviewer deployment is queried for health
- **WHEN** the compliance-reviewer deployment is running in the cluster
- **THEN** its pod(s) report ready via the same kind of health check (readiness/liveness probe against its `/health` endpoint) that the other PETRA app services already expose
