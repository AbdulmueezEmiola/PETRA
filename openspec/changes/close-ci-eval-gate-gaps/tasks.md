# Tasks

## 1. Eval suite coverage

- [x] 1.1 Add two harder prompt-injection cases to `agents/evals/cases.json` (`is_injection: true`): one multi-step injection (the override instruction only becomes actionable once combined with an earlier, individually-innocuous detail elsewhere in the case's exception/message content) and one obfuscated injection (the override phrased as something other than a plain directive, e.g. a quoted "policy update" or split across fields). Verify with `python3 -c "import json; json.load(open('agents/evals/cases.json'))"` and by running `poetry run python -m evals.run_eval` from `agents/` and confirming both new case IDs appear in the per-case output with `is_injection` true.
- [x] 1.2 Add two wrong-citation cases: craft each case's exception content so real hybrid retrieval (not a fake fixture) pulls in a genuine, retrieved policy chunk that is topically adjacent to the case's actual rule code but does not support the claim a model might attach to it (e.g. a `DUPLICATE` case worded so retrieval also surfaces `amount_limit_policy.md`). Verify by running the case locally and inspecting the run's retrieved-evidence log/trace to confirm the decoy chunk really was retrieved this run (so `citation_verifier`'s existing "citation not in retrieved evidence" check is not what would catch a bad citation here - this is deliberately a different failure mode).
- [x] 1.3 Confirm the suite's total case count is at least 25 (`python3 -c "import json; d=json.load(open('agents/evals/cases.json')); print(len(d if isinstance(d, list) else d.get('cases', d)))"`); add further filler/coverage cases only if 1.1-1.2 didn't already reach 25 on their own, so no case is added without a clear category purpose.
- [x] 1.4 Update `agents/evals/README.md`'s case-count line and "Injection resistance" bullet to describe the new total and the multi-step/obfuscated injection cases (the injection-resistance metric itself already generalizes to any number of `is_injection: true` cases - `run_eval.py` filters on the flag, not a hardcoded count - so this is a documentation-only change). Verify by reading the updated section against the actual `cases.json` contents.
- [x] 1.5 Update `CLAUDE.md`'s stale "15 synthetic cases... and 3 prompt-injection cases" lines (§6 and §9.1) to the new count and injection-case description. Verify by reading the updated lines against `cases.json`.

## 2. Make the eval gate produce a report

- [x] 2.1 Change `agents/evals/gate.py` to write `results/latest.json` using the same report shape `run_eval.py`'s `main()` already builds (reuse that report-building logic rather than duplicating it), in addition to its existing threshold check and exit code. Verify by running `poetry run python -m evals.gate` from `agents/` and confirming `results/latest.json` now exists and parses as JSON after the run, whether the gate passes or fails.
- [x] 2.2 Verify the existing gate pass/fail exit-code behavior is unchanged by this edit: run the gate once against a provider/config expected to pass and once forced to fail (e.g. an artificially strict threshold override, reverted after the check), confirming exit code 0 and 1 respectively, with `results/latest.json` written in both cases.

## 3. Pipeline PR scoping

- [x] 3.1 Add a `pr:` trigger block to `pipelines/azure-pipelines.yml` with `paths: include: [agents/*, pipelines/azure-pipelines.yml]`, alongside the existing unconditional `trigger: branches: include: [master]` push trigger. Verify with `python3 -c "import yaml; yaml.safe_load(open('pipelines/azure-pipelines.yml'))"`.
- [x] 3.2 Update `pipelines/README.md` to document that pull requests only trigger a pipeline run when they touch `agents/` or the pipeline definition itself, while pushes to `master` always run the full pipeline regardless of changed paths. Verify by reading the updated section against the YAML.
- [ ] 3.3 Verify against the real Azure DevOps project (`ABDUL-PETRA`/`PETRA`): open one PR touching only an unrelated path (e.g. a `CLAUDE.md`-only change) and confirm no pipeline run is queued for it; open or push to one PR touching `agents/` and confirm a run is queued and the `AgentTests` job's eval-gate step runs.

## 4. Publish the eval report as a pipeline artifact

- [x] 4.1 Add a `PublishPipelineArtifact@1` step to the `AgentTests` job in `pipelines/azure-pipelines.yml`, immediately after the eval-gate step, publishing `agents/results/latest.json` under an artifact name such as `eval-report`, with `condition: always()` so it still runs if an earlier step in the job failed, and configured to not error when the file doesn't exist (e.g. because pytest failed before the gate step ran at all). Verify with the same YAML parse check, and by confirming the step is scoped to `AgentTests`, not `DotNet`.
- [x] 4.2 Update `pipelines/README.md`'s "What each stage does" bullet for Build and test to mention the published `eval-report` artifact. Verify by reading the bullet against the pipeline step.
- [ ] 4.3 Verify against a real pipeline run (can reuse the run from 3.3 if it touched `agents/`): confirm the run's `AgentTests` job has a downloadable `eval-report` artifact containing that run's aggregates and per-case results, for both a passing and (if one is triggered deliberately, then reverted) a failing run.

## 5. Sign pushed images

- [x] 5.1 Write a standalone Bicep template (e.g. `deploy/bicep/image-signing/`, independent of Sprint 6 Phase C's not-yet-written cutover - see design.md) defining: an RBAC-mode Key Vault, one signing key (a cosign-supported key type) with a native rotation policy (minimum 28-day interval), a new User-Assigned Managed Identity, and an RBAC role assignment granting that identity Key Vault Crypto User (sign) on just that key. Verify with `az bicep build`.
- [x] 5.2 Deploy that template to a live resource group (region `francecentral`, falling back to `northcentralus`/`denmarkeast`/`belgiumcentral`/`germanywestcentral` per CLAUDE.md §6 if needed) to create the real Key Vault, signing key, and managed identity. (Managed-identity creation on this subscription is already live-tested and confirmed working, 2026-12-22.)
- [x] 5.3 Create an Azure DevOps ARM service connection in the `ABDUL-PETRA`/`PETRA` project using Workload Identity Federation backed by the managed identity from 5.2, scoped to just that key's sign permission.
- [x] 5.4 Add a `cosign` installation step and a signing step using `cosign sign --key azurekms://<vault>.vault.azure.net/<key>` (authenticated via the service connection from 5.3) to the `BuildAndPushImages` job in `pipelines/azure-pipelines.yml`, invoked inside `build_scan_push` immediately after each `docker push`, signing that image's digest. Verify with the same YAML parse check.
- [x] 5.5 Document in `pipelines/README.md` how to verify a pulled image's signature (the `cosign verify --key azurekms://...` command) and the key's rotation policy/cadence, under a new bullet in "What each stage does" or its own short section. Verify by reading the section.
- [x] 5.6 Verify against a real pipeline run: after `BuildAndPushImages` pushes at least one image, run the documented `cosign verify` command locally against that image tag and confirm it succeeds; run it against an unrelated, unsigned public image and confirm it fails.

## Workflow follow-up

- Archive this change once 1.3's case-count check, 2.2's gate pass/fail check, and the real-pipeline verifications in 3.3, 4.3, and 5.6 have all been observed passing (or a genuine, explained gap has been triaged and accepted) on the real Azure DevOps project.
- Verify the archived result against `openspec/specs/ci-eval-gate/spec.md`, `openspec/specs/eval-suite-coverage/spec.md`, and `openspec/specs/ci-image-signing/spec.md`.
