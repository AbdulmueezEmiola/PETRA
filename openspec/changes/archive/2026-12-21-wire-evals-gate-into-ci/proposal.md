# Proposal

## Why

`agents/evals/gate.py` is a real, runnable quality gate (accuracy, citation groundedness, injection resistance, confident-wrong rate) over the agent's LangGraph triage pipeline, but nothing in CI calls it. The `AgentTests` job in `pipelines/azure-pipelines.yml` only runs the agent's pytest smoke tests today, with a comment noting evals "need model API keys, not run here." Without the gate running on every push, a change that regresses the agent's policy adherence (a worse prompt, a retrieval change, a provider swap) can land on `master` with nothing catching it until someone runs the eval suite by hand. Gemini's free tier (used for the measured 93%-accuracy comparison in `agents/evals/README.md`) makes it practical to run the full 15-case suite on every push at no cost, so this is the point to close the gap.

## What Changes

- Add `GEMINI_API_KEY` as a secret Azure Pipelines variable, documented alongside the existing `GHCR_PAT`/`GITHUB_STATUS_READ_TOKEN`/`GITOPS_PAT` table in `pipelines/README.md`.
- Add a non-secret pipeline variable, `evalProvider` (default `gemini`), to the `variables:` block of `pipelines/azure-pipelines.yml`, so the provider the gate runs against is a one-line edit rather than something buried in a step's `env:` block. `router.py`'s `PETRA_MODEL_PROVIDER` already makes every tier resolve to whichever provider this names — Ollama is not a viable alternative here (it needs a local model daemon a Microsoft-hosted agent doesn't have), so in practice this is a Gemini ↔ Anthropic switch.
- In the `AgentTests` job, after the existing pytest step, run `poetry run python -m evals.gate` with `PETRA_MODEL_PROVIDER: $(evalProvider)` and `GEMINI_API_KEY: $(GEMINI_API_KEY)` set on the step.
- A non-zero exit from `evals.gate` fails the `AgentTests` job, which blocks the downstream `JenkinsContractGate` → `BuildAndPushImages` → `UpdateGitOps` stages via the existing `dependsOn` chain — the same way a failing pytest or `dotnet test` step already does.
- Document in `pipelines/README.md` that switching `evalProvider` to `anthropic` also requires adding an `ANTHROPIC_API_KEY` secret, and that doing so has a real per-push cost (unlike Gemini's free tier).
- Update the stale "evals need model API keys, not run here" step comment, the `pipelines/README.md` "Build and test" bullet, and the two places that currently say the gate "isn't wired into" a CI pipeline (`agents/evals/gate.py`'s module docstring and `agents/evals/README.md`) now that it is.

## Capabilities

### New Capabilities

- `ci-eval-gate`: the automated quality gate that runs the AI triage agent's eval suite in CI, the provider it runs against, and the pass/fail behavior that gates the rest of the pipeline on regression.

### Modified Capabilities

None — this is the first spec for this capability; there is no existing `ci-eval-gate` (or similarly named) spec to modify. (The broader pipeline's other stages — security scans, image build/push, GitOps update — are existing, already-built behavior this change does not touch, so they are left undocumented here rather than retrofitted into a catch-all spec.)

## Impact

- **`pipelines/azure-pipelines.yml`**: new `evalProvider` variable; `AgentTests` job gains a step and secret-backed/variable-backed env vars.
- **`pipelines/README.md`**: secrets table, provider-switch note, and stage-description bullet.
- **`agents/evals/gate.py`**, **`agents/evals/README.md`**: docstring/README text describing the gate as not wired into CI becomes inaccurate and needs updating.
- **Cost/quota**: with `evalProvider: gemini` (the default), every push to `master` makes a real Gemini API call per eval case (~15 cases × 2-3 calls each) against the free tier's 15 requests/minute limit; `GeminiProvider` already retries 429s with backoff, so this adds latency to the job on a busy day rather than failing it. Switching to `anthropic` trades that latency/rate-limit risk for a real per-push dollar cost.
- **No application code changes** — the agent's graph, providers, and retrieval are unchanged; this only wires an existing script into an existing pipeline.
