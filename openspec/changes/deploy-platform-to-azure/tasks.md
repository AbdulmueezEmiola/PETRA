# Tasks

## 1. Bootstrap and one-time setup

- [x] 1.1 Write `deploy/bicep/bootstrap/` creating `rg-petra-deploy`, `rg-petra-platform` with its `instance` tag, and the two federated identities with the roles in `design.md`. Verify `az bicep build` passes and a what-if shows only those resources.
- [x] 1.2 Start `docs/runbooks/migration-to-azure.md` with a first-time setup section: provider registration, bootstrap, service connections, the `petra-azure` environment, approval timeout, branch check, fork setting and secret variables. Verify each step names its command or portal page.
- [ ] 1.3 Owner runs the bootstrap and completes the Azure DevOps setup, including removing the Contributor role Azure DevOps gives `id-petra-whatif`. Verify that identity holds only its two read and what-if roles, that a test run using the what-if connection can read the platform group but is refused when creating a resource, and that the deploy connection is refused outside `master`.
- [x] 1.4 Inspect all PETRA images for files or values not in the public repo, then the owner makes the packages public. Verify every image can be pulled without logging in.

## 2. Platform templates: data and messaging

- [x] 2.1 Create `deploy/bicep/platform/main.bicep` and `demo.bicepparam` with region, instance suffix, sizes, `deployApps` and network mode as parameters. Verify `az bicep build` passes and no subscription ID, tenant ID, email or IP address is committed.
- [x] 2.2 Add modules for Log Analytics, Application Insights and the per-app managed identities. Verify with `az bicep build`.
- [x] 2.3 Add the SQL module: Entra-only login, the migration identity as administrator, the size parameter and the firewall rule Container Apps needs. Verify with `az bicep build`.
- [x] 2.4 Add the Cosmos module (serverless, keys disabled, database `petra`, container `audit`, partition key `/paymentId`) and the Storage module (shared keys disabled, container `payment-files`), with data roles only for the apps that use them. Verify with `az bicep build`.
- [x] 2.5 Add the Event Hubs module (Standard, the five topics in `EventTypes.cs`, a send-and-listen rule) and the Redis module (B0, RediSearch, RedisJSON, Enterprise clustering, No Eviction, no high availability). Verify with `az bicep build`.
- [x] 2.6 Add the Key Vault module: 7-day retention, purge protection never set to false, the Event Hubs, Redis, Gemini and Application Insights secrets, and access per secret per identity. Verify the compiled template's outputs contain no secret.
- [x] 2.7 Correct the purge-protection comment in `deploy/bicep/image-signing/main.bicep` to match what 2.6 shows about the tenant. Verify it no longer claims a policy that was not found.

## 3. Platform templates: applications

- [x] 3.1 Add the Container Apps environment and a reusable app module covering identity, vault references, ingress, probes and one replica. Verify with `az bicep build`.
- [x] 3.2 Define the eight apps with the settings from `prepare-services-for-azure`: Production environment, `Auth__Mode=DevHeader`, Gemini as the model provider, internal ingress, and `web` external with the IP rule. Verify each setting name against the code that reads it.
- [x] 3.3 Extend the migration image to apply per-identity database grants after the migrations, using explicit SIDs and read-only access for `mcp`. Verify by running it twice against a local SQL container with a password-login test path.
- [x] 3.4 Add the migration job and the smoke job, plus the smoke script described in `design.md`. Verify the script passes against compose and names the failed step when a service is stopped. (Verified on kind instead of compose, accepted by the owner.)
- [x] 3.5 Add the budget module with a switch, taking the email from a secret parameter. Verify with `az bicep build` with it on and off.

## 4. Pipeline

- [x] 4.1 Add the pull request what-if stage, running only when `deploy/bicep/platform/` changed. Verify with two throwaway pull requests, one touching the templates and one not.
- [x] 4.2 Add `WhatIfAzure` after `BuildAndPushImages` on `master`. Verify its log lists the expected resources and that `UpdateGitOps` runs independently.
- [x] 4.3 Add `DeployAzure` targeting `petra-azure`, running the four phases and supporting `infraOnly`. Verify a rejected run changes nothing in Azure.
- [x] 4.4 Add the `signImages` switch. Verify one run with it on, whose image passes `cosign verify`, and one with it off, which shows the warning.
- [x] 4.5 Update `pipelines/README.md` with the new stages, the approval step, the signing switch and known what-if noise. Verify it against the YAML.

## 5. Teardown

- [x] 5.1 Write `deploy/scripts/teardown-azure.sh` to confirm the target, empty the platform group, wait for deletion and set a new `instance` tag. Verify that it refuses any other group and does nothing when not confirmed.
- [ ] 5.2 Document teardown and the manual cost check in the runbook. Verify the commands run as written.

## 6. First deployment

- [x] 6.1 Approve a deployment to the empty group. Verify it completes and its smoke check passes. If capacity is refused, remove any partial Container Apps environment and try the next region.
- [x] 6.2 Run the full flow through `web` in a browser. Verify it works from the approved address and is refused from another network.
- [ ] 6.3 Check the access rules: SQL password login refused, `mcp` identity cannot write, an app cannot read another app's secret, and no secrets in app settings or deployment outputs. Verify each result is noted in the runbook.
- [x] 6.4 Find the upload and approval traces in Application Insights. Verify each is connected, and add the queries used to the runbook.
- [ ] 6.5 Run the teardown, then deploy again immediately. Verify the group was emptied, the signing vault and pipeline identities remained, and the second deployment passes.
- [ ] 6.6 Save evidence: the what-if output, approval, passing run, traces and a demo recording, with the IP address, email and IDs removed. Verify nothing sensitive is visible before committing any of it.

## 7. Data migration

- [x] 7.1 Write the cutover section of the runbook: the order in `design.md`, drain checks, count comparisons, rollback and the point of no return. Verify each step has a command and an expected result.
- [x] 7.2 Write repeatable copy scripts in `deploy/scripts/` for audit events and archived files, plus the `BlobUri` rewrite. Verify by copying between two local emulator instances twice with no duplicates.
- [ ] 7.3 Rehearse the SQL export and import into an `infraOnly` deployment, including the temporary administrator and firewall access it needs. Verify the counts match and that the next full deployment removes that access.
- [ ] 7.4 Load kind with sample data, including resolved exceptions, then run the real cutover. Verify all counts match, a migrated exception opens with its timeline, and the smoke check passes.
- [ ] 7.5 Test the rollback before opening Azure for uploads. Verify kind resumes with its data.
- [ ] 7.6 Record what happened in the runbook: date, durations, counts, problems and fixes. Verify it describes the real run and not the plan.

## 8. Decision record and project docs

- [x] 8.1 Write `docs/adr/0006-container-apps-vs-aks.md` in the existing ADR format, covering what was given up and what would change the decision. Verify it states that it replaces the AKS target.
- [x] 8.2 Update the README, the project-level CLAUDE.md (sections 4, 6, 9.2 and 10) and the job-coverage row in the Build Guide. Verify no text still describes AKS as the current target.

## 9. Final checks

- [ ] 9.1 Verify the kind and Argo CD path still works on the final commit.
- [ ] 9.2 Before Azure access ends, confirm with the school what is being disabled, collect any missing evidence, run a final teardown and set the `signImages` and `deployAzure` pipeline variables to `false` if the subscription is being disabled. Verify a later push to `master` still publishes images and skips the Azure stages.

## 10. Found during the first deployment

- [x] 10.1 Request a standard (`WorkloadProfiles`) environment explicitly. Verify the deployed environment reports that mode and accepts both jobs.
- [x] 10.2 Put the exception queue's two Redis keys in one cluster slot. Verify with a test comparing their slots, and that the smoke check passes on Azure.
- [x] 10.3 Make the teardown handle resource names with spaces. Verify it empties a group containing `Application Insights Smart Detection`.
- [x] 10.4 Report an exhausted model quota as inconclusive. Verify with tests that the gate stops, exits with its own code and writes a marked report.
- [x] 10.5 Add the `evalGate` switch. Verify a `master` run with it off shows the warning and still publishes images.
- [ ] 10.6 Delete the `evalGate` variable once the Gemini quota allows. Verify the next `master` run evaluates the agent.
- [ ] 10.7 Test the `deployAzure` switch. Verify a `master` run with it `false` skips the Azure stages and still publishes images and updates kind.

## Workflow follow-up

- Archive after `prepare-services-for-azure`. Task 9.2 is timed to the end of Azure access, so it follows `add-private-networking` if both are finished in time.
