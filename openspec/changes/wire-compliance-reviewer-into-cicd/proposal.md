# Proposal

## Why

`agents/compliance_reviewer` (added in `add-supervisor-specialist-agents`) is a real, separately-deployable AutoGen service with its own 18-test pytest suite, but nothing in CI/CD knows it exists. `pipelines/azure-pipelines.yml`'s `AgentTests` job only installs and tests `agents/` (`petra_assistant`); Jenkins only runs `Petra.ContractTests`. Neither runs `agents/compliance_reviewer`'s own tests, so a regression there (a broken fact-extraction rule, a schema change, a prompt that stops producing valid JSON) can land on `master` with nothing catching it. Separately, the service has no `Dockerfile`, no entry in the `BuildAndPushImages` stage, and no Kubernetes manifest, Helm chart, or Argo CD `Application` — unlike `petra_assistant`, which has all four (`deploy/docker/Dockerfile.agent`, its own chart at `deploy/k8s/charts/petra-assistant/`, `deploy/argocd/application-petra-assistant.yaml`). Today the compliance-reviewer only runs via `poetry run uvicorn` on a developer's own machine; it has no path into the `kind`/AKS deployment target the rest of Sprint 6 built, so the supervisor graph's compliance-review specialist can never actually run as part of a deployed system, only locally. This is a gap left over from `add-supervisor-specialist-agents` landing after Sprint 6 Phase A's container/GitOps work, not a new requirement.

## What Changes

- Add a pytest step for `agents/compliance_reviewer`'s own test suite to the `AgentTests` job in `pipelines/azure-pipelines.yml`, installed and run the same way `agents/`'s own tests are (`poetry install` / `poetry run pytest tests/ -v`), using `env -u VIRTUAL_ENV` per this repo's documented Poetry-isolation gotcha (CLAUDE.md §8) so it cannot corrupt or be corrupted by `agents/`'s own virtualenv when both run in the same job.
- A failing compliance-reviewer test fails the `AgentTests` job, which already blocks `JenkinsContractGate` → `BuildAndPushImages` → `UpdateGitOps` via the existing `dependsOn` chain — the same way a failing agent pytest or `dotnet test` step already does. No new gating mechanism.
- Add `deploy/docker/Dockerfile.compliance-reviewer` (same shape as `Dockerfile.agent`: Python base image, Poetry install, `uvicorn compliance_reviewer.api:app`).
- Add a `build_scan_push` call for it in the `BuildAndPushImages` stage, pushing `ghcr.io/$(ghcrOwner)/compliance-reviewer:$(imageTag)` alongside the other 7 images (8th image, 9th tag).
- Add a Kubernetes deployment path for the service and wire it into Argo CD, in whichever of the two shapes design.md settles on (its own chart + `Application`, mirroring `petra_assistant`'s independent GitOps ownership; or a second `Deployment`/`Service` folded into the existing `petra-assistant` chart, since compliance-reviewer has exactly one caller) — this decision and its consequences are recorded in `design.md`, not re-litigated here.
- Document the new pipeline step, image, and deployment path in `pipelines/README.md` and `deploy/k8s/README.md` (or the agent chart's own README, depending on the design.md decision), the same way existing images/services are documented there.

## Capabilities

### New Capabilities

- `compliance-reviewer-ci-tests`: CI runs `agents/compliance_reviewer`'s own test suite on every push, gating the rest of the pipeline on failure the same way the agent's and the .NET services' own tests do.
- `compliance-reviewer-deployment`: the compliance-reviewer service is built as a scanned container image, pushed to the registry, and deployed via the same Argo CD GitOps loop as every other PETRA service, so it runs in the `kind`/AKS target rather than only on a developer's own machine.

### Modified Capabilities

None — `openspec list --specs` shows no existing specs in this project yet (nothing from prior changes, including `wire-evals-gate-into-ci`, has been archived/synced into `openspec/specs/`), so there is no existing capability for the image-build-and-push pipeline or the GitOps deployment loop to modify. Both new capabilities above describe genuinely new system behavior (this service entering CI and the deployment loop for the first time), not a change to an existing documented one.

## Impact

- **`pipelines/azure-pipelines.yml`**: `AgentTests` job gains a step; `BuildAndPushImages` gains one more `build_scan_push` call (8th image, 9th tag after `ingestion-api`'s migrate variant).
- **`pipelines/README.md`**: documents the new test step and image, matching the existing per-image/per-stage documentation.
- **`deploy/docker/`**: new `Dockerfile.compliance-reviewer`.
- **`deploy/k8s/`** and/or **`deploy/argocd/`**: new manifest(s) — exact shape (own chart+Application vs. folded into `petra-assistant`'s) is design.md's decision to make, not fixed here.
- **No application code changes** in `agents/compliance_reviewer` or `agents/petra_assistant` itself — this only wires the existing, already-tested service into the existing pipeline and deployment machinery built for every other PETRA service.
- **Cost**: one more image build+scan+push per pipeline run (a few minutes of Microsoft-hosted build time); no new recurring cloud cost until Sprint 6 Phase C's live Azure deployment actually happens (still not done, per CLAUDE.md §6) — this only extends what already runs against the local `kind` target.
