# Proposal

## Why

The `wire-evals-gate-into-ci` change wired `evals.gate` into the `AgentTests` job, but a fuller CI-hardening brief for the same gate named five more things that change never covered. Checking the real pipeline (`pipelines/azure-pipelines.yml`), the eval suite (`agents/evals/cases.json`), and commit history against that brief surfaces four concrete, still-open gaps: every PR runs the Gemini-backed eval gate regardless of what it touches (no `pr:`/`paths` scoping), a gate run produces no artifact an operator can inspect after the job ends (`gate.py` never writes `results/latest.json`, only `run_eval.py`'s own CLI entrypoint does), the eval suite's harder failure modes (prompt injection past the first attempt, fabricated/wrong citations) aren't deliberately grown even though the suite has gained other cases since, and nothing on the image supply chain proves a `ghcr.io` image pushed by this pipeline actually came from it. Each is a real, demoable gap for a project whose interview story includes "how do you know the agent isn't hallucinating citations" and "what happens when you swap the model" - the second question extends naturally to "what happens when CI swaps the image."

## What Changes

- Scope the eval-gate step (and, pragmatically, the whole pipeline trigger) so pull requests that touch neither `agents/**` nor the pipeline definition itself don't spend Gemini calls, while every push to `master` still runs it regardless of changed paths (a regression could come from a change the path filter doesn't anticipate).
- Make `evals.gate` produce the same `results/latest.json` report `run_eval.py`'s CLI entrypoint already writes, and publish it as a named pipeline artifact from the `AgentTests` job on every run (pass or fail), so a gate failure is debuggable from the run page instead of only from the console log.
- Grow `agents/evals/cases.json` with dedicated harder-injection cases (multi-step/obfuscated attempts, not just a single direct override ask) and new wrong-citation cases (a citation that cites a real `doc_id`/`chunk_id` that does not actually support the claim attached to it - distinct from the existing citation-verifier check, which only catches citations to evidence *not retrieved this run*), bringing the suite to roughly 25 cases, and update the stale case-count language in `agents/evals/README.md` and `CLAUDE.md`.
- Sign every image `BuildAndPushImages` pushes to `ghcr.io` with `cosign` (keyless/OIDC signing, consistent with a Microsoft-hosted Azure Pipelines agent having no durable private-key storage), and document how to verify a pulled image's signature.

## Capabilities

### New Capabilities

- `eval-suite-coverage`: the triage agent's eval suite (`agents/evals/cases.json`) maintains a minimum case count and includes dedicated categories for harder prompt-injection attempts and citation-fabrication ("wrong-citation") cases, so the eval gate's pass/fail signal keeps meaning as the agent evolves.
- `ci-image-signing`: every container image `pipelines/azure-pipelines.yml`'s `BuildAndPushImages` stage pushes to `ghcr.io` is signed, and that signature is verifiable against the image digest.

### Modified Capabilities

- `ci-eval-gate`: adds requirements that (a) the eval-gate step only runs for a pipeline trigger relevant to the agent - a push to `master`, or a PR touching `agents/**` or the pipeline definition itself - and (b) every eval-gate run (pass or fail) publishes its report as a named pipeline artifact.

## Impact

- **`pipelines/azure-pipelines.yml`**: add a `pr:` trigger block with `paths` filtering (plus the push trigger's existing unconditional behavior on `master`), add a `PublishPipelineArtifact@1` step after the eval-gate step, add a signing step in `BuildAndPushImages` after each push.
- **`agents/evals/gate.py`** and/or **`agents/evals/run_eval.py`**: the gate's run must write `results/latest.json` the same way the CLI entrypoint does, so there is a report file to publish.
- **`agents/evals/cases.json`**, **`agents/evals/README.md`**: new cases; updated case-count and category documentation.
- **`pipelines/README.md`**: document the PR path-scoping behavior, the published artifact, and how to verify a signed image with `cosign verify`.
- **`CLAUDE.md`**: correct the stale "15 cases... 3 prompt-injection cases" count once the suite grows.
- **Cost/quota**: PR path-scoping *reduces* Gemini call volume (fewer unrelated PRs trigger the gate); growing the suite to ~25 cases increases each triggered run's call count proportionally, still within Gemini's free tier per the existing design rationale in the archived `wire-evals-gate-into-ci` change.
- **No `.NET` or agent-graph application code changes** - this is pipeline wiring, eval-suite content, and documentation, matching the scope precedent set by `wire-evals-gate-into-ci`.
