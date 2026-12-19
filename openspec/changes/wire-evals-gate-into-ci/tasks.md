# Tasks

## 1. Pipeline wiring

- [x] 1.1 Add an `evalProvider` variable (default `gemini`) to the `variables:` block of `pipelines/azure-pipelines.yml`. Verify with `python3 -c "import yaml; yaml.safe_load(open('pipelines/azure-pipelines.yml'))"`.
- [x] 1.2 Add a new step to the `AgentTests` job, after the existing pytest step, running `poetry run python -m evals.gate` from the `agents/` directory, with `env: { PETRA_MODEL_PROVIDER: $(evalProvider), GEMINI_API_KEY: $(GEMINI_API_KEY) }` and no `PETRA_MODEL_FALLBACK_PROVIDER` set (per design.md's single-provider-per-run decision). Verify with the same YAML parse check, and by confirming the new step appears only under `AgentTests`, not `DotNet`.
- [x] 1.3 Update the existing pytest step's `displayName` (currently "agent pytest (smoke tests - evals need model API keys, not run here)") to remove the now-false "not run here" claim. Verify by reading the diff.

## 2. Documentation

- [x] 2.1 Add `GEMINI_API_KEY` to the secrets table in `pipelines/README.md`'s "Setting up Azure Pipelines" step 2, alongside `GHCR_PAT`/`GITHUB_STATUS_READ_TOKEN`/`GITOPS_PAT`, with its purpose ("runs the agent eval-quality gate against Gemini") and scope ("Google AI Studio API key, no special scope"). Verify the table still renders as valid Markdown.
- [x] 2.2 In the same section, add a note that switching `evalProvider` to `anthropic` requires also adding an `ANTHROPIC_API_KEY` secret and incurs a real per-run dollar cost, unlike the Gemini default. Verify by reading the rendered section.
- [x] 2.3 Update the "Build and test" bullet under `pipelines/README.md`'s "What each stage does" to state that the agent eval-quality gate (`evals.gate`) now runs in `AgentTests` against `evalProvider`, replacing the sentence that says evals are "not something to spend on every push." Verify by reading the bullet against the actual pipeline step.
- [x] 2.4 Update `agents/evals/gate.py`'s module docstring, which currently states this repo "has no CI pipeline yet for any part of the stack" and that the gate "isn't wired into one" — both now false. Verify by reading the updated docstring.
- [x] 2.5 Update `agents/evals/README.md`'s "Gate thresholds" section, which has the same "isn't wired into one" sentence. Verify by reading the updated section.
- [x] 2.6 Update `CLAUDE.md` §6 (the Sprint 6 Phase B bullet, and the Sprint 5 Phase 4 evaluation bullet) and §9.1's "Evaluation — built" line to note the eval gate is now wired into the `AgentTests` job, per the project's own "update this section when status changes materially" rule. (§9.2 item 3, on inspection, is about the separate Azure App Insights/alerts item, not the eval gate — left untouched, flagged to the user rather than edited to force a match.) Verify by reading the updated sections for consistency with the actual pipeline state.

## 3. Verification

- [x] 3.1 Locally dry-run the gate exactly as CI will invoke it: `cd agents && PETRA_MODEL_PROVIDER=gemini GEMINI_API_KEY=<key> poetry run python -m evals.gate`, and confirm it exits 0 against current thresholds, consistent with the measured numbers already in `agents/evals/README.md` (93% accuracy on Gemini). Verify by the command's own `GATE PASSED` output and exit code. Ran for real: GATE PASSED, 100% accuracy/citation groundedness/injection resistance, 0% confident-wrong (model-version drift from the README's 93% snapshot, not a regression — still well clear of the 80% threshold).
- [ ] 3.2 Add the `GEMINI_API_KEY` secret pipeline variable in the real Azure DevOps project (`ABDUL-PETRA`/`PETRA`), per design.md's Migration Plan, before merging this change. Verify by triggering a real pipeline run and confirming the `AgentTests` job's new step authenticates successfully (fails only for a genuine threshold reason, if at all, not a missing-secret auth error).

## Workflow follow-up

- Archive this change once the pipeline run in 3.2 has been observed passing (or a genuine, explained threshold failure has been triaged) on the real Azure DevOps project.
- Verify the archived result against `openspec/specs/ci-eval-gate/spec.md`.
