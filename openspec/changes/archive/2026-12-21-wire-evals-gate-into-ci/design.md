# Design

## Context

See `proposal.md` for motivation and `specs/ci-eval-gate/spec.md` for the behavior contract. Relevant current state:

- `pipelines/azure-pipelines.yml`'s `AgentTests` job already does `pip install poetry`, `cd agents`, `poetry install`, `poetry run pytest tests/ -v` in one `script:` block, on a Microsoft-hosted `ubuntu-latest` agent.
- `agents/evals/gate.py` runs the real graph end-to-end up to `human_approval`, faking only the two MCP read calls (`agents/evals/README.md`) — no live `Petra.Mcp`, SQL, Kafka, or Redis is needed, and `evals/telemetry_capture.py` uses an in-memory OTel exporter, so no Jaeger/OTLP endpoint is needed either. The gate's only external dependency is network access to whichever model provider it's configured against.
- `router.py` resolves every tier (`critic`/`standard`/`escalated`) from `PETRA_MODEL_PROVIDER` unless a per-tier override is set; none are set today, so one env var controls the whole run.
- Secrets already flow into this pipeline as **secret pipeline variables** mapped into a step's `env:` block (`GITHUB_TOKEN: $(GITHUB_STATUS_READ_TOKEN)`, `GITOPS_PAT: $(GITOPS_PAT)`), documented in a table in `pipelines/README.md`. This change follows that existing pattern rather than introducing a new secrets mechanism (e.g. a variable group or Key Vault).
- Per the question resolved during proposal review: the gate will run against exactly one provider per run, with no `PETRA_MODEL_FALLBACK_PROVIDER` wiring, so a run's measured accuracy/groundedness/injection-resistance numbers stay attributable to one named model rather than a blend.

## Goals / Non-Goals

**Goals:**
- Run `evals.gate` on every push, failing the build on regression, with the same secret-variable pattern the pipeline already uses.
- Make the provider a one-line pipeline-variable change, not a step rewrite.

**Non-Goals:**
- Changing `agents/petra_assistant` application code, the graph, providers, or retrieval — this change is pipeline wiring and documentation only (per proposal.md's Impact section).
- Adding provider fallback/resilience inside the gate run (explicitly rejected above, for measurement-integrity reasons, not overlooked).
- Running `agents/evals/` outside Azure Pipelines (e.g. in the Jenkins contract stage) — Jenkins's role in this pipeline is the distinct-tool XML contract gate (`pipelines/README.md`), unrelated to the agent.

## Decisions

**A separate, named step for the eval gate, not appended to the existing pytest `script:` block.**
Alternative considered: extend the existing single `script:` block (matching how the `DotNet` job runs two `dotnet test` invocations in one block). Rejected because pytest failures and eval-quality regressions are different kinds of signal an operator needs to tell apart at a glance in the Azure DevOps UI; one block exiting non-zero can't show which command failed without opening the log. A second step keeps the job's two checks independently visible, and costs nothing extra: poetry's venv is created once per job on the same agent VM and is reused by later steps in that job without re-running `poetry install`.

**Provider selection via a new top-level pipeline variable, `evalProvider` (default `gemini`), not a hardcoded value in the step.**
Mirrors how `dotnetVersion`, `ghcrOwner`, and `imageTag` are already declared in the `variables:` block and referenced with `$(...)`. Mapped into the step as `PETRA_MODEL_PROVIDER: $(evalProvider)`. Switching to `anthropic` later is a one-line edit to that variable's value (plus adding the `ANTHROPIC_API_KEY` secret, called out in `pipelines/README.md`) — no changes to the step's structure.

**`GEMINI_API_KEY` added as a secret pipeline variable, following the existing table in `pipelines/README.md`.**
Same mechanism as `GHCR_PAT`/`GITHUB_STATUS_READ_TOKEN`/`GITOPS_PAT`: added via Pipeline → Edit → Variables, marked secret, mapped into the step's `env:` block (Azure Pipelines does not auto-inject secret variables into script environments, by design — they must be explicitly mapped, which is also why `GEMINI_API_KEY` appears in the step's `env:` and not inline in the script).

**No gate-level timeout override.**
`GeminiProvider` already retries 429/500/503 with backoff (per `agents/evals/README.md`), and the default Azure Pipelines job timeout (60 minutes) comfortably covers a slower, rate-limited run of 15 cases. Adding a custom timeout would risk failing a run that was simply rate-limited rather than actually regressed.

## Risks / Trade-offs

- **Gemini free-tier rate limiting (15 req/min) slows the job on a busy day** → Mitigated by `GeminiProvider`'s existing retry/backoff; accepted as added latency, not a failure mode.
- **A genuine Gemini outage or quota exhaustion fails the gate for reasons unrelated to code quality, blocking every push** → Accepted trade-off of the single-provider decision (see Decisions). Recovery is a re-run once the provider recovers, or a temporary `evalProvider: anthropic` switch — both manual, deliberate operator actions rather than silent automatic fallback.
- **Switching `evalProvider` to `anthropic` later adds a real per-push dollar cost** → Mitigated by keeping `gemini` as the committed default and documenting the cost tradeoff in `pipelines/README.md` at the point where the variable is introduced, so a future switch is an informed choice, not a surprise bill.
- **Stale documentation**: `agents/evals/gate.py`'s module docstring and `agents/evals/README.md` both currently state the gate "isn't wired into" a CI pipeline. Left unfixed, this would actively mislead the next reader. In scope for this change (see proposal.md's Impact section).

## Migration Plan

1. Add the `GEMINI_API_KEY` secret pipeline variable in Azure DevOps *before* merging the YAML change (Pipeline → Edit → Variables), so the first run against the new step doesn't fail on a missing secret.
2. Merge the `pipelines/azure-pipelines.yml` change (new `evalProvider` variable, new step in `AgentTests`) and the documentation updates together.
3. Rollback, if the gate proves too flaky or costly in practice: revert the commit, or as a lighter-weight interim step, comment out the eval-gate step while leaving `GEMINI_API_KEY` and `evalProvider` in place for a quick re-enable.
