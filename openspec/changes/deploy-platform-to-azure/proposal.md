# Proposal

## Why

The roles PETRA targets ask for production Azure experience and an on-premises-to-Azure migration, but PETRA runs only on kind; the image-signing Key Vault is its only Azure resource. The available Azure for Students access is expected to end around the end of January 2027, so the platform has to be deployed, demonstrated and recorded before then.

Depends on `prepare-services-for-azure`. Followed by `add-private-networking`.

## What Changes

- New Bicep under `deploy/bicep/platform/`: one Container Apps environment with eight apps, Event Hubs, Azure SQL, Cosmos DB, Storage, Azure Managed Redis, Key Vault, Log Analytics, Application Insights, a budget alert, and one managed identity per app that needs one.
- New one-time Bicep under `deploy/bicep/bootstrap/`: the platform resource group plus the pipeline's own identities, kept outside that group so teardown cannot remove them.
- New pipeline stages: what-if on pull requests that touch the platform templates, what-if on `master`, then a manually approved `DeployAzure` that deploys infrastructure, migrates the database, deploys the apps and runs a smoke check.
- A teardown script that empties the platform resource group and prepares new names for the next deployment.
- `docs/runbooks/migration-to-azure.md`: the cutover plan for SQL, Cosmos and archived files, rollback to kind, and a record of what happened when it was run.
- `docs/adr/0006-container-apps-vs-aks.md`, which replaces the AKS target in the Build Guide and CLAUDE.md.
- A pipeline switch to turn image signing off if its vault becomes unavailable. It stays on by default.
- A second switch, `deployAzure`, that skips the Azure stages once the subscription is gone.
- A third switch, `evalGate`, for getting past an exhausted Gemini quota, and a separate inconclusive result when that quota runs out.
- The exception queue's Redis keys are renamed so that they work on a clustered Redis.

## Capabilities

### New Capabilities

- `azure-platform`: what the deployed Azure platform provides, who can reach it, how services get their credentials, and that the full payment flow works on it.
- `azure-deployment-pipeline`: how changes to the platform are previewed, approved, deployed in order and checked.
- `azure-platform-teardown`: how the platform is removed and rebuilt, and how its cost stays bounded.
- `azure-migration`: how existing data moves from the kind environment to Azure, and how to return.

### Modified Capabilities

- `ci-pr-validation`: pull requests touching the platform templates also run a what-if preview; the new deployment stages never run for a pull request; a push to `master` now also previews the platform and offers a deployment for approval, unless the Azure stages are switched off.
- `ci-eval-gate`: the gate can be switched off with a visible warning, and an exhausted model quota is reported as inconclusive.

## Impact

- **New**: `deploy/bicep/platform/`, `deploy/bicep/bootstrap/`, `deploy/scripts/`, the runbook and ADR 0006.
- **Pipeline**: `pipelines/azure-pipelines.yml`, `pipelines/README.md`.
- **Agent evaluation**: `agents/evals/` and its tests.
- **Exception queue**: `RedisExceptionQueue.cs` and its tests.
- **Images**: the migration image also applies database grants. All PETRA packages on `ghcr.io` become public.
- **Azure DevOps**: two service connections and one environment with an approval, set up by hand.
- **Unchanged**: the kind and Argo CD path keeps deploying automatically and remains the rollback target.
- **Cost**: draws on a fixed CA$143 credit.
- **Not included**: Entra ID sign-in, private networking (`add-private-networking`), and a second Azure environment, since the subscription allows only one Container Apps environment.
