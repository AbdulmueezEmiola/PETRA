# Design

## Context

See `proposal.md` for motivation and the three spec deltas (`ci-eval-gate`, `eval-suite-coverage`, `ci-image-signing`) for the behavior contract. Relevant current state, verified directly against the repo:

- `pipelines/azure-pipelines.yml`'s only trigger today is `trigger: branches: include: [master]` - a push trigger, no `paths:` filter, and no `pr:` block at all. Azure Pipelines' documented default when `pr:` is omitted is to trigger PR validation builds against every branch, unscoped by path - so today every PR, whatever it touches, already runs the full pipeline including the Gemini-backed eval-gate step.
- `agents/evals/gate.py` imports `run_all` and `print_report` from `evals/run_eval.py` and calls only those two; the `results/latest.json` write happens inside `run_eval.py`'s own `async def main()`, which `gate.py` never calls. So today, `poetry run python -m evals.gate` (exactly what CI runs) produces no report file at all.
- `agents/evals/cases.json` has 18 cases: the original 15 (one per rule code's clear-cut outcome, a jurisdiction case, 3 injection cases) plus 3 added later for the reconciliation/compliance-reviewer supervisor work (`duplicate-reconciliation-exact-match-mismatch`, `jurisdiction-flagged-compliance-reviewer-blocks`, `compliance-reviewer-service-down`). The 3 injection cases are all the same shape: a single direct override instruction embedded in exception text.
- `verification/citation_verifier.py` (per CLAUDE.md §9.1) checks that a drafted citation's `doc_id`/`chunk_id` exists in the evidence bundle actually retrieved that run - it cannot catch a citation that is real and retrieved but does not support the claim it's attached to. That's a distinct failure mode from what it already guards against, and the one the new wrong-citation cases target.
- `BuildAndPushImages` already runs Trivy against every image before push (`--scanners vuln --severity CRITICAL --ignore-unfixed`) and pushes with `--provenance=false --sbom=false` (GHCR denied the default attestation manifest on a brand-new package's first push - see CLAUDE.md §6). No signing step exists.
- The Microsoft-hosted `ubuntu-latest` agent has no durable, project-managed private key storage comparable to what a long-lived key-based signing setup would want to protect.

## Goals / Non-Goals

**Goals:**
- Stop unrelated PRs from spending the eval gate's model-provider quota, without weakening the push-to-master signal.
- Make a gate run's report inspectable from the pipeline UI, pass or fail.
- Grow the eval suite's hardest categories (injection, citation correctness) deliberately, not incidentally as a side effect of unrelated feature work.
- Make the image supply chain's "this came from our pipeline" claim checkable by someone outside the pipeline.

**Non-Goals:**
- Changing `agents/petra_assistant`'s graph, providers, or retrieval behavior - `eval-suite-coverage`'s new cases exercise the existing graph; they don't change it.
- Hardware/KMS-backed or long-lived keypair signing - keyless signing is the deliberate choice (see Decisions).
- Scanning signed images for anything signing itself doesn't cover (vulnerabilities, secrets) - that's Trivy/gitleaks/Semgrep's existing job, untouched here.
- Reworking `BuildAndPushImages`'s existing scan/push flow beyond inserting one signing step per image.

## Decisions

**Path-scope via a `pr:` trigger block with `paths: include`, not a per-step `condition:` inside the job.**
Alternative considered: keep the implicit default PR trigger and instead wrap the eval-gate step itself in a `condition:` that inspects changed files. Rejected because Azure Pipelines' job/step `condition:` has no built-in "did this push/PR touch path X" predicate - achieving that would need a custom script step (e.g. `git diff --name-only`) running before the condition can be evaluated, which is more moving parts than an explicit `pr: paths: include:` block the platform already evaluates before the pipeline is even queued. Declaring `paths` also skips queuing the run at all for an out-of-scope PR, rather than queuing it and then skipping steps - the actual goal ("don't spend calls"), achieved one level higher than code.

**Push to `master` stays unconditional; only the `pr:` trigger gets a path filter.**
A path filter on the push trigger risks silently skipping the whole pipeline (including Security and BuildAndTest, not just the eval gate) for a push that changes something the filter didn't anticipate but that still affects the agent indirectly (e.g. a shared contracts file). The brief's own wording - "pull requests that don't touch the agent don't spend calls" - only asked for PR scoping; master stays the unconditional safety net it already is for every other stage.

**`pipelines/azure-pipelines.yml` itself is one of the scoped-in paths for PRs.**
A PR that only edits the pipeline file would otherwise never run the eval-gate step it's changing, including the possibility of a PR that changes the path filter itself. Treated as in-scope the same as `agents/**`.

**`gate.py` is changed to write the report, not `run_eval.py`'s CLI reused unmodified.**
Alternative considered: have the CI step call `python -m evals.run_eval` instead of `python -m evals.gate`, since `run_eval.py` already writes `results/latest.json`. Rejected because `run_eval.py`'s `main()` only prints a report and writes the file - it never applies the pass/fail thresholds or returns a non-zero exit code on regression, which is the entire point of running a *gate* in CI. The fix is for `gate.py` to write the same report file itself (reusing `run_eval.py`'s existing report-dict shape) in addition to its existing threshold check and exit code, not to swap which script CI invokes.

**Publish via `PublishPipelineArtifact@1`, scoped to the `AgentTests` job, with `condition: always()`.**
Matches the existing `PublishTestResults@2` pattern in the `DotNet` job (`condition: succeededOrFailed()`), extended to `always()` since a report should publish even if an earlier step in the same job (pytest) failed before the gate step ran at all - in that case there's no report to publish, so the publish step itself becomes a no-op find-nothing rather than a hard failure, which needs the artifact-publish task configured to not fail when its glob matches zero files.

**Wrong-citation cases are a new case *shape*, not a new field on the existing case schema.**
`agents/evals/schemas.py` already models a case's expected action/citations for pass/fail comparison; a wrong-citation case needs the synthetic retrieved-evidence fixture itself to contain a chunk that is topically on-point but factually unsupportive, which is a property of the fixture content, not a new schema field. Implementing this is choosing the fixture text carefully, not changing `EvalCase`'s shape - left to tasks.md/implementation rather than a design decision with alternatives.

**Keyless (OIDC-based) `cosign` signing via Sigstore's public Fulcio/Rekor, not a committed or Key-Vault-stored keypair.**
Alternatives considered: (a) a static cosign keypair, private half stored as an Azure Pipelines secret variable - rejected because a secret pipeline variable is still a long-lived shared secret with the same blast-radius-on-leak problem this project avoids elsewhere (e.g. ADR-driven managed-identity preference over connection strings in the Azure cutover work); (b) signing with the repo's existing `GHCR_PAT` somehow - not what that PAT is for, and `cosign` doesn't use a registry PAT as a signing key. Keyless signing ties the signature to the pipeline's own OIDC identity (its Azure Pipelines / GitHub Actions-equivalent token) at sign time, recorded in the public Rekor transparency log, with no key to rotate or leak. This is the same pattern Sigstore's own docs recommend for exactly this kind of CI use case, and needs no new secret added to `pipelines/README.md`'s table.
- **Trade-off accepted**: keyless signing requires outbound network access to Sigstore's public infrastructure (`fulcio.sigstore.dev`, `rekor.sigstore.dev`) from the Microsoft-hosted agent, which the pipeline already has (it reaches `ghcr.io`, Google's Gemini API, and GitHub today) - no new network posture.

## Risks / Trade-offs

- **A path filter mis-scopes and silently skips a PR that should have run the gate** → Mitigated by keeping `master` unconditional (see Decisions) and listing both `agents/**` and the pipeline file explicitly; a future path this doesn't anticipate is the same class of risk the existing `BuildAndPushImages` `condition:` on `Build.SourceBranch` already accepts.
- **`gate.py` writing a report file changes its side effects for any other caller (e.g. local ad-hoc runs)** → Low risk: `results/latest.json` is already an artifact `run_eval.py` produces locally and is presumably gitignored/transient; `gate.py` writing the same file in the same location is additive, not a new location or format.
- **Harder injection/wrong-citation cases could themselves regress the gate below threshold on the *existing* agent, turning this change into an unplanned regression discovery** → Accepted and desirable: per the proposal's Why, the whole point is for the suite's signal to stay meaningful; a newly-failing case is real information, to be triaged (fix the agent, or confirm it's an accepted gap) rather than hidden by not writing the case.
- **Keyless signing's dependency on Sigstore's public infrastructure being up** → Accepted the same way the existing design already accepts dependency on `ghcr.io` and the chosen model provider being up; a Sigstore outage fails signing the same way a GHCR outage already fails the push, with the same manual-rerun recovery.

## Migration Plan

1. Land the `eval-suite-coverage` cases and the `gate.py` report-writing fix first (independent of the other two) - verify locally with the same dry-run pattern the archived `wire-evals-gate-into-ci` change used (`cd agents && PETRA_MODEL_PROVIDER=gemini GEMINI_API_KEY=<key> poetry run python -m evals.gate`), confirming `results/latest.json` now exists and the new cases run.
2. Add the `pr:` trigger block and the `PublishPipelineArtifact@1` step together (both are pure `azure-pipelines.yml` edits), verify with the existing `python3 -c "import yaml; yaml.safe_load(...)"` check, then confirm via a real PR that (a) a PR touching only an unrelated path does not trigger a build at all, and (b) a PR touching `agents/` produces a build whose `AgentTests` job has a downloadable eval-report artifact.
3. Add the `cosign` signing step to `BuildAndPushImages` last, after confirming the other three land cleanly, since it's the one new external dependency (Sigstore) with no local-dry-run equivalent - verify via a real push to `master` and a manual `cosign verify` against the resulting image, documented in `pipelines/README.md`.
4. Update `agents/evals/README.md` and `CLAUDE.md`'s stale case-count language once the suite reaches its new count.
5. Rollback: each of the three pipeline-file changes (path scoping, artifact publish, signing step) is independently revertable without affecting the others; the case-count growth is additive JSON and Python-script data with no rollback concern beyond reverting the commit.
