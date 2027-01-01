# Design

## Context

See `proposal.md` for motivation. Checked on 2026-12-24 against the real subscription:

- **Regions**: only `francecentral`, `northcentralus`, `denmarkeast`, `belgiumcentral` and `germanywestcentral` are allowed.
- **Policies**: no visible assignment denies public network access, SQL passwords or storage keys. Assignments above the subscription may not be visible.
- **Container Apps**: at most one environment, none in use.
- **Providers**: all those needed are registered.
- **Managed Redis**: Balanced B0 with RediSearch, RedisJSON, Enterprise clustering and No Eviction passed portal validation in `francecentral`. Nothing was created.
- **Credit**: CA$143, nominally until September 2027, but the school plans to disable access around the end of January 2027.

From the repository:

- Outbox publishers in two services poll SQL every second, so a serverless database never pauses while the apps run.
- `PaymentFiles.BlobUri` stores full URLs, which on kind point at Azurite.
- The agent's checkpointer needs RediSearch and RedisJSON, which rules out Azure Cache for Redis.
- `UpdateGitOps` already depends only on `BuildAndPushImages`.

## Goals / Non-Goals

**Goals:**
- A repeatable build, use and teardown cycle that anyone can follow from the runbook.
- Templates that also work in another subscription: no subscription ID, tenant ID or globally unique name is hardcoded.
- Networking exposed as a setting, so `add-private-networking` extends the templates.

**Non-Goals:**
- High availability, autoscaling or multiple regions. Every app runs one replica.
- Zero-downtime migration.
- Managed identity for Event Hubs and Redis.

## Decisions

**Container Apps instead of AKS.**
Eight small containers with no need for Kubernetes APIs do not justify a cluster's node cost and upkeep. kind and Argo CD already demonstrate Kubernetes. ADR 0006 records this and what would change the decision.

**A standard environment, requested explicitly.**
The template sets `environmentMode: 'WorkloadProfiles'`. With no mode set, the first deployment was given an Express environment, for a reason we did not find. Express rejects the migration and smoke jobs, and lacks the Key Vault references and internal service discovery the apps depend on. The mode of our existing environment was corrected by deleting and recreating it.

**Two resource groups.**
`rg-petra-deploy` holds the pipeline identities; `rg-petra-platform` holds everything disposable. Deleting a resource group removes role assignments scoped to it, which would lock the pipeline out of the next deployment. So teardown empties the platform group instead of deleting it. Alternative: subscription-wide pipeline rights, rejected as far too broad.

**Names carry an instance suffix stored as a tag on the platform group.**
The vault stays soft-deleted for its retention period, so its name cannot be reused straight away. Teardown writes a new `instance` tag; Bicep reads `resourceGroup().tags.instance` for all globally unique names. Names therefore stay the same across deployments and change only after a teardown. Retention is set to 7 days, the minimum, and purge protection is left unset or true, never false.

**Two pipeline identities, both federated.**
- `id-petra-deploy`: Contributor on the platform group, plus permission to assign only the specific roles the templates need. Its service connection has a branch check allowing only `master`.
- `id-petra-whatif`: read access plus the what-if action, used for all previews. Pull requests can edit pipeline YAML, so nothing they can reach may change resources. Previews use the validation level that does not need write access, with placeholder values for secrets.

Creating a service connection makes Azure DevOps grant its identity Contributor on the chosen scope. For `id-petra-whatif` that defeats the separation, so setup removes the role and checks that it is gone. It must be checked again whenever the connection is edited.

Fork builds must not receive service connections; the setting is checked during setup.

**Deployment runs in phases from one template.**
```
infrastructure (deployApps=false) -> migration job -> apps (deployApps=true) -> smoke job
```
Apps poll tables from startup, so the schema has to exist first. A run-time option, `infraOnly`, stops after the first phase; the data migration needs it.

**Migration job applies EF Core migrations, then database grants.**
Its identity is the SQL server's Entra administrator. It creates one database user per app identity using the identity's client ID as an explicit SID, which avoids a directory lookup the school tenant may block. `mcp` gets read-only access; the other services get read and write. SQL password login is off. The script can be run repeatedly.

**Credentials.**

| Dependency | Method |
|---|---|
| SQL, Cosmos, Blob | Managed identity; Cosmos keys and storage shared keys disabled |
| Event Hubs, Redis | Key, written to Key Vault by Bicep |
| Gemini, Application Insights | Key Vault, supplied by the pipeline or Bicep |

Apps read vault secrets through Container Apps' Key Vault references, and each identity can read only the secrets it uses. Bicep writes secrets through the management API, so the pipeline needs no access to read them. No secret appears in template outputs.

**Only `web` is public.**
It accepts traffic only from an IP address held in a secret pipeline variable. Other HTTP apps have internal ingress; `processing-functions` has none. SQL, Cosmos, Storage, Event Hubs, Redis and Key Vault keep public endpoints until `add-private-networking`, protected by TLS and credentials.

**Redis keys that change together share a slot.**
Azure Managed Redis is clustered and rejects a transaction whose keys are in different slots. The exception queue updates two keys in one transaction, so both carry the same hash tag: `{exceptions}:open` and `{exceptions}:data`. The local Redis is not clustered and cannot reveal this mistake, so a test compares the two slots.

**The smoke check runs inside the environment.**
Pipeline agents are outside the IP allowlist. A Container Apps job uploads a freshly generated file with current value dates and a unique reference, waits for the exception, runs triage, requests and approves the decision, and waits for the agent to finalize. It uses the header identities and calls the internal apps directly, so a separate manual check covers `web`.

**Sizes.**
Event Hubs Standard with one throughput unit and five topics; Cosmos serverless; Redis Balanced B0 without high availability or persistence; one replica per app at 0.25-0.5 vCPU. SQL size is a parameter: the serverless free offer where available, otherwise a small fixed tier. At 0.5 vCore, the free allowance of 100,000 vCore-seconds lasts about 2.3 days of running time, so on exhaustion it bills rather than stopping mid-demo.

**Approval settings live in Azure DevOps.**
`DeployAzure` targets the `petra-azure` environment, which requires the owner's approval and expires after a few hours. The run waits after what-if, so the preview is what gets approved.

**Signing switch.**
The signing vault is in the subscription that may be disabled. A `signImages` pipeline variable, on by default, lets image publishing continue without it. Turning it off prints a warning in the run. Moving the key to another subscription remains the better long-term fix.

**Azure switch.**
`deployAzure`, on by default, skips the three Azure stages when set to `false`, so the pipeline keeps working for kind once the subscription is gone. The service connections must still exist, because Azure Pipelines checks them even for skipped stages.

**Evaluation switch and inconclusive result.**
The evaluation gate runs on Gemini's free tier, and running out of quota stopped `master` from publishing images. Quota exhaustion now ends the gate as inconclusive: it still blocks, but is not reported as a quality drop. `evalGate`, on by default, skips the gate with a warning when a run has to go ahead anyway. It is for temporary use. Alternative: let inconclusive runs pass, rejected because unchecked changes would then ship unnoticed.

## Risks / Trade-offs

- [Access ends before the work is finished] → Aim for the full flow by mid-January; capture evidence as each step works; confirm with the school what ends and when; tear down before the cutoff.
- [Redis or Container Apps capacity is refused at creation] → Region is a parameter. Remove the partly created environment before trying the next region, because only one is allowed.
- [Azure adds resources the templates do not declare, such as the `Application Insights Smart Detection` action group] → Teardown deletes whatever the group contains, and handles names with spaces.
- [Header authentication on a public URL] → IP allowlist, synthetic data, short sessions, and plain documentation that it does not verify identity.
- [Redis loses paused triage runs if it fails] → Accepted for a demo; the run can be started again.
- [What-if reports noise or cannot evaluate some values] → It informs the approver and does not decide. Known noise is listed in `pipelines/README.md`.
- [A budget alert does not stop spending] → Teardown after each session is the real control.
- [Making packages public cannot be undone] → Inspect every image for files that are not in the public repo first.
- [The Gemini free tier rate-limits, and the gate, smoke check and demo share its quota] → The smoke check allows for retries and reports a rate limit separately from a broken deployment.

## Migration Plan

1. Run the bootstrap template once and complete the Azure DevOps setup.
2. Prove a fresh deployment and smoke check with no migrated data, then tear down.
3. Deploy with `infraOnly`, then rehearse the data move.
4. Cut over, in this order: stop uploads on kind; finish or list paused triage runs; wait until the outbox is empty and every consumer has caught up; export SQL and import it into the empty Azure database; copy audit documents and archived files; rewrite `BlobUri`; run the full deployment, whose migration step then finds nothing to apply; let the exception queue rebuild from SQL; compare counts; run the smoke check.
5. Kafka topics and Redis are not copied. Drained topics hold nothing needed, and the queue is rebuilt.
6. **Rollback**: kind stays intact but stopped. Before Azure accepts new uploads, rollback means starting kind again. After that, returning loses whatever was created on Azure, so the runbook marks this as the point of no return.

## Open Questions

- What exactly will the school disable: the credit, the subscription or the account? Templates and evidence are planned for the worst case.

Answered by the first deployment on 2027-01-01, in `francecentral`:

- The subscription offers the free SQL database.
- It supports budgets.
- Capacity was available for every resource, including Managed Redis and Container Apps.
