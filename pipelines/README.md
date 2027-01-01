# CI/CD pipeline

```
push to master (AbdulmueezEmiola/PETRA)
        |
        +--> Azure Pipelines                      Jenkins (local, polls every ~2 min)
        |      Security: gitleaks, Semgrep                |
        |      Build & test: .NET + agent pytest/evals      v
        |      Jenkins gate: polls GitHub's commit   dotnet test tests/Petra.ContractTests
        |      status API, waits for a result <----  posts pending/success/failure
        |      Build/scan/push 8 images to ghcr.io    as a commit status on GitHub
        |      Bump tags in petra-gitops
        |      Preview Azure changes, then wait for approval to deploy them
        v
  Argo CD (watching petra-gitops) syncs the new image tags into kind
```

Jenkins and Azure Pipelines never talk to each other directly - Jenkins runs
on a developer's own machine, unreachable from a Microsoft-hosted Azure
Pipelines agent in the cloud. Both only ever need to reach GitHub, so GitHub
commit statuses are the handoff point in both directions.

A push to `master` always runs the full pipeline above, regardless of which
paths it changed. A pull request now also always queues a run of `Security`
and `BuildAndTest` - gitleaks, Semgrep, `dotnet test`, and the agent's
pytest smoke tests all run on every PR, whatever it touches, so a PR that
only changes `.NET` or Angular code still gets real test/security coverage
before merge.

Some things are scoped more narrowly, deliberately, for different reasons:

- The `AgentTests` job's Gemini-backed eval-gate step runs on a PR only
  when that PR's diff touches `agents/**` or `pipelines/azure-pipelines.yml`
  itself - a `DetectAgentsChange` step inside the job checks this with
  `git diff` against the PR's target branch, not a pipeline-level trigger
  filter, so it doesn't also decide whether `Security`/`BuildAndTest` run at
  all. A push to `master` always runs the eval gate regardless of path.
- `PreviewAzure` runs only on a pull request, and only calls Azure when the diff
  touches `deploy/bicep/platform/`.
- `JenkinsContractGate`, `BuildAndPushImages`, `UpdateGitOps`, `WhatIfAzure` and
  `DeployAzure` don't run on a pull request at all - only for a push to `master`. `JenkinsContractGate`
  specifically has to be excluded, not just skipped by its dependents: see
  "What each stage does" below for why.

## Setting up Azure Pipelines

1. In the Azure DevOps project (`ABDUL-PETRA`/`PETRA`), go to **Pipelines →
   New pipeline → GitHub**, authorize the Azure Pipelines GitHub App against
   `AbdulmueezEmiola/PETRA`, and point it at `pipelines/azure-pipelines.yml`
   ("Existing Azure Pipelines YAML file").
2. Add these as **secret** pipeline variables (Pipeline → Edit → Variables),
   not plain variables, and not committed anywhere:

   | Variable | What it is | Scopes needed |
   |---|---|---|
   | `GHCR_PAT` | a GitHub PAT for pushing images to `ghcr.io` | `write:packages`, `read:packages` |
   | `GITHUB_STATUS_READ_TOKEN` | a GitHub PAT for reading the Jenkins commit status | none required for a public repo's statuses, but an authenticated request gets 5,000 req/hour instead of 60 - worth it given this polls every 15s |
   | `GITOPS_PAT` | a GitHub PAT for pushing to `AbdulmueezEmiola/petra-gitops` | `repo` |
   | `GEMINI_API_KEY` | runs the agent eval-quality gate (`agents/evals/gate.py`) against Gemini in `AgentTests` | Google AI Studio API key, no special scope |

   Classic PATs are simplest here; fine-grained PATs work too if scoped per-repo to `PETRA` and `petra-gitops` respectively.

   The `evalProvider` pipeline variable (declared in `azure-pipelines.yml`,
   default `gemini`) picks which provider the eval gate runs against.
   Switching it to `anthropic` also requires adding an `ANTHROPIC_API_KEY`
   secret the same way, and trades Gemini's free tier for a real dollar cost
   on every push - a deliberate choice to make deliberately, not a one-line
   edit to make lightly.

3. **Image signing service connection**: `BuildAndPushImages` signs every
   image with `cosign` against an Azure Key Vault-held key, authenticated via
   an Azure DevOps **service connection** named `petra-image-signing-kv`
   (Project Settings → Service connections → New → Azure Resource Manager →
   Workload identity federation, identity type Managed Identity), pointed at
   the `id-image-signing` managed identity that
   `deploy/bicep/image-signing/main.bicep` provisions. That Bicep is deployed
   separately (`az deployment group create`), not by this pipeline - it's
   deliberately standalone, independent of the Azure platform (see
   `openspec/changes/close-ci-eval-gate-gaps/design.md`).
   No secret variable is needed here: the service connection authenticates
   via OIDC, and the managed identity already holds the Key Vault Crypto User
   role scoped to just the signing key.
4. **Make the `ghcr.io` packages public** once the first push succeeds
   (Package settings on github.com → Change visibility). `BuildAndPushImages`
   switches `imagePullPolicy` from `Never` to `IfNotPresent` in
   `petra-gitops` (see `scripts/bump-gitops-tags.sh`) - `kind` actually
   pulls these now, and a private package needs an `imagePullSecret` on
   every Deployment that a public package doesn't. Given this is a public
   portfolio project with no sensitive content baked into the images
   themselves, public is the simpler and more consistent choice; the
   `imagePullSecret` route is the alternative if you'd rather keep them
   private.

5. **Azure platform**: two more service connections (`petra-azure-whatif` and
   `petra-azure-deploy`), the `petra-azure` environment with its approval, and
   the `PETRA_ALLOWED_IP` and `PETRA_BUDGET_EMAIL` secret variables. Follow
   "First-time setup" in
   [`docs/runbooks/migration-to-azure.md`](../docs/runbooks/migration-to-azure.md).
   The connections must exist before these stages reach any branch, or Azure
   Pipelines rejects every run.

## Setting up Jenkins

Run it locally, with Docker access (it needs to run the `.NET SDK` image
as its own build agent):

```bash
docker run -d --name jenkins \
  -p 8080:8080 \
  -v jenkins_home:/var/jenkins_home \
  -v /var/run/docker.sock:/var/run/docker.sock \
  jenkinsci/blueocean
```

1. Complete the Jenkins setup wizard (`http://localhost:8080`), install the
   suggested plugins plus **Docker Pipeline** (lets `agent { docker {...} }`
   work) and **Git**.
2. **Credential**: Manage Jenkins → Credentials → add a "Secret text"
   credential with ID `github-status-token`, holding a GitHub PAT with
   `repo:status` scope (classic PAT - this is the one Jenkins itself uses
   to *write* the commit status, separate from `GITHUB_STATUS_READ_TOKEN`
   above, which only reads).
3. **Job**: New Item → Pipeline. Under "Pipeline", choose "Pipeline script
   from SCM", SCM: Git, repository URL
   `https://github.com/AbdulmueezEmiola/PETRA.git`, script path
   `pipelines/Jenkinsfile`. The `pollSCM('H/2 * * * *')` trigger inside the
   Jenkinsfile itself handles polling - no webhook, no inbound connectivity
   to your machine needed.

## What each stage does

- **Security** (`gitleaks`, `Semgrep`) - runs first, blocks everything else
  on a hit.
- **Build and test** - `dotnet build` + `Petra.UnitTests` + the new
  `Petra.ContractTests` (schema-validates every file under
  `contracts/samples/`), plus the agent's pytest smoke tests,
  `agents/compliance_reviewer`'s own pytest suite (a separate Poetry
  project installed/run with `env -u VIRTUAL_ENV` so it can't share or
  corrupt `agents/`'s own virtualenv in the same job - see CLAUDE.md §8),
  and the agent's eval-quality gate (`evals.gate`, run against
  `evalProvider`, default `gemini`) - a non-zero exit from either test
  suite or the gate fails `AgentTests` and blocks every later stage, the
  same as a failing `dotnet test` run. Neither Python suite needs a live
  model/network dependency to run. The eval-gate step itself only runs on a
  push to `master`, or on a PR whose `DetectAgentsChange` step finds a
  changed path under `agents/` or `pipelines/azure-pipelines.yml` - every
  other PR still gets the pytest smoke tests, just not the Gemini call. Every
  `AgentTests` run that reaches the gate (pass or fail) publishes its report
  as a pipeline artifact named `eval-report`
  (`agents/evals/results/latest.json` - aggregates and per-case results), so
  a regression is inspectable from the run page without a local re-run.
  Deliberately not run here: `Petra.IntegrationTests` (needs Testcontainers -
  SQL, Kafka, Cosmos, Azurite, Redis - more CI infrastructure than this phase
  scopes in).
- **Jenkins gate** - the required, distinct-tool stage from the Build
  Guide's own checklist; polls for the result above. Runs only for a push
  to `master` (`condition: ... eq(variables['Build.SourceBranch'],
  'refs/heads/master')`), not for a pull request: Jenkins (`pipelines/Jenkinsfile`)
  is a plain `pollSCM` job with no PR-ref fetch configured, so it only ever
  builds `master` and never posts a status for a PR's merge-ref commit -
  without this condition, a PR build would reach this stage and either time
  out after 900s or get cancelled if the PR closes first while still polling.
- **Build, scan, push** - 8 Dockerfiles, 9 tags (`Dockerfile.ingestion-api`
  has both its normal and `migrate` targets; `Dockerfile.compliance-reviewer`
  is the 8th image, for `agents/compliance_reviewer`'s own service), each
  scanned with Trivy (`--severity CRITICAL --ignore-unfixed` - a deliberate
  bar: HIGH findings in third-party base-image OS packages are common and
  not something this project can act on directly, so CRITICAL-with-a-fix is
  the actionable threshold) before being pushed, then signed with `cosign`
  against the Azure Key Vault-held key (see "Verifying a signed image"
  below) - a failed sign fails the stage, the same as a failed scan or push.
- **Update GitOps** - the actual deploy trigger: commits the new tags into
  `petra-gitops`, which Argo CD is watching (see
  `deploy/k8s/README.md`'s "Git source" section for why that's a separate
  repo at all).

- **Preview Azure** (`PreviewAzure` on a pull request, `WhatIfAzure` on
  `master`) - runs `az deployment group what-if` on the platform templates, with
  placeholder secrets and an identity that can only read.
- **Deploy to Azure** (`DeployAzure`) - waits for approval on the `petra-azure`
  environment, then runs infrastructure, database migrations and grants, apps,
  and a smoke check (`deploy/scripts/smoke_check.py`) that takes one payment
  through the whole flow. Each step must pass before the next starts. Rejecting
  it, or letting it expire, changes nothing in Azure, and `UpdateGitOps` doesn't
  wait for it. To deploy only the infrastructure, start a run by hand and tick
  **Azure: deploy infrastructure only**.

## Reading the what-if preview

The preview is there to inform the approver; it doesn't block anything. Expect
some noise:

- **Secrets and the IP rule show as changed**, because the preview uses
  placeholders for them.
- **Values that only exist after deployment**, such as keys, host names and
  identity IDs, show as unevaluated expressions. Role assignments that depend on
  them may be listed as unsupported or missing.
- **Defaults that Azure fills in** can show as deletions or modifications of
  properties the templates never set.

Look for resources being deleted or created that you didn't expect. Add any
other noise seen in real runs to this list.

## Turning image signing off

Signing is on by default, and a failed signature fails the run. If the signing
vault becomes unavailable, add a pipeline variable `signImages` with the value
`false` (Pipeline → Edit → Variables). Images are then built, scanned and pushed
unsigned, and each run shows a warning. Delete the variable to turn signing back
on. No commit is needed either way.

## Turning the agent evaluation off

Every push to `master` runs the evaluation gate, and so do pull requests that
touch the agent or the pipeline. To get a deployment through while the model
provider's quota is used up, add a pipeline variable `evalGate` with the value
`false` (Pipeline → Edit → Variables). Each run then shows a warning and
publishes a note instead of a report. The agent's other tests still run.

Meant to be temporary: the gate is what stops a worse agent from being released.
Delete the variable to turn it back on.

## Turning the Azure stages off

The Azure stages run by default, and a failed preview fails the run. When the
subscription is no longer available, add a pipeline variable `deployAzure` with
the value `false` (Pipeline → Edit → Variables). `PreviewAzure`, `WhatIfAzure`
and `DeployAzure` are then skipped; everything else, including the `kind`
deployment, still runs. Delete the variable to turn them back on.

- **Set `signImages` to `false` as well:** the signing vault is in the same
  subscription.
- **Keep the service connections.** Azure Pipelines checks that they exist before
  a run starts, even for stages that will be skipped.
- **It doesn't delete anything in Azure.** Run `deploy/scripts/teardown-azure.sh`
  first, while you still have access.

## Verifying a signed image

Every image this pipeline pushes to `ghcr.io` is signed with `cosign`
against a key held in Azure Key Vault (`kv-sign-knqxgyy5sjkfw`, key
`cosign-signing-key` - see `deploy/bicep/image-signing/main.bicep`). The
vault never hands out the private key; verification only ever needs the
public half.

**If you have Azure AD read access to the key** (anyone granted Key Vault
Crypto User or similar on it - this isn't the default for an outside
verifier):

```bash
cosign verify --key azurekms://kv-sign-knqxgyy5sjkfw.vault.azure.net/cosign-signing-key \
  --rekor-threshold=0 \
  ghcr.io/abdulmueezemiola/<image>:<tag>
```

This resolves to whichever key version is current, which is correct for
anything signed since the most recent rotation. `--rekor-threshold=0` is
required, not optional here, and isn't actually weakening anything for this
setup: signing uses `--tlog-upload=false` (see `pipelines/azure-pipelines.yml`)
- no entry is ever written to Sigstore's public Rekor log in the first
place, deliberately, since this project doesn't depend on Sigstore's public
infrastructure at all (that's the reason it's Key Vault signing, not
keyless - see `openspec/changes/close-ci-eval-gate-gaps/design.md`). The
flag just tells `verify` not to look for a log entry that was never meant
to exist, rather than skipping a real check. (Older cosign versions call
this flag `--insecure-ignore-tlog` instead - deprecated, same effect.)

Reading the key's public half needs an Azure AD role on it - by design,
only the `id-image-signing` managed identity has one. A human verifying
manually (including the subscription owner - Key Vault RBAC data access is
never implied by Owner/Contributor) needs a one-time grant:

```bash
MY_OID=$(az ad signed-in-user show --query id -o tsv)
az role assignment create --role "Key Vault Crypto User" \
  --assignee-object-id "$MY_OID" --assignee-principal-type User \
  --scope "/subscriptions/<sub-id>/resourceGroups/rg-petra-signing/providers/Microsoft.KeyVault/vaults/kv-sign-knqxgyy5sjkfw/keys/cosign-signing-key"
```

**Fully offline, no Azure account needed at all** - export the public key
once (still needs the grant above, just for this one read) and verify
against the file from then on with no further Azure access:

```bash
cosign public-key --key azurekms://kv-sign-knqxgyy5sjkfw.vault.azure.net/cosign-signing-key > cosign.pub
cosign verify --key cosign.pub --rekor-threshold=0 ghcr.io/abdulmueezemiola/<image>:<tag>
```

Either command fails clearly against an image this pipeline didn't push, or
one whose content changed after signing - that's the whole point.

**Rotation**: the key auto-rotates every 28 days (Key Vault's minimum
allowed interval for a creation-based rotation policy) with no action
needed to keep signing new images working. The one thing to remember:
rotation creates a *new version* of the key, not a new key, and an image
signed before the most recent rotation was signed with the *previous*
version. The unversioned `azurekms://.../cosign-signing-key` form above
always resolves to the current version, so it verifies anything signed
since the last rotation but **not** anything older - for that, export and
verify against that specific version's public key instead
(`azurekms://.../cosign-signing-key/<version>`, found via `az keyvault key
list-versions`).

## Local validation (no Azure DevOps account needed)

```bash
# YAML is well-formed
python3 -c "import yaml; yaml.safe_load(open('pipelines/azure-pipelines.yml'))"

# Scripts are syntactically valid
bash -n pipelines/scripts/wait-for-jenkins-status.sh
bash -n pipelines/scripts/bump-gitops-tags.sh

# Bicep compiles
az bicep build --file deploy/bicep/platform/main.bicep --stdout > /dev/null
az bicep build --file deploy/bicep/bootstrap/main.bicep --stdout > /dev/null

# The contract tests the Jenkins stage runs
dotnet test tests/Petra.ContractTests
```
