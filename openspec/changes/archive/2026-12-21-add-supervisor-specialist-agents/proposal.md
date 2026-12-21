# Proposal

## Why

PETRA's Sprint 5 AI assistant today is a single LangGraph graph that both drafts a triage recommendation and owns the one human-approval gate. It has no reconciliation behavior — `RECON_MISMATCH`/`DUPLICATE` exceptions get an LLM-drafted recommendation grounded only in policy text and the agent's own exception read, never checked against `ExpectedPayments` or ledger/posting history — and no compliance check distinct from the triage graph's own quality-focused `critique` step. A genuine supervisor-plus-specialists architecture, with one specialist deliberately built on a second, non-LangGraph framework, is the next concrete step toward the multi-agent orchestration this project's AI-native-engineer target posting names directly, and it closes a real gap: payment reconciliation and policy compliance are not actually checked today.

## What Changes

- Split the existing 7-node graph into a **triage specialist** (`classify_severity → retrieve_context → draft_recommendation → verify_citations → critique`, including its retry-to-`retrieve_context` edge, unchanged) and a new top-level **supervisor** graph that owns the only `human_approval` interrupt and `finalize` step. The triage specialist's own severity/recommendation/citation/critique behavior does not change; it simply stops short of approval. All 15 existing eval cases must keep passing unchanged.
- New **supervisor** flow: `supervisor → triage` (+ **reconciliation**, in parallel, when the exception's rule code is `RECON_MISMATCH` or `DUPLICATE`) `→ compliance review → human_approval (interrupt) → finalize`. Exactly one human gate exists for every exception, regardless of how many specialists ran.
- New **reconciliation specialist** (LangGraph, read-only, same process as triage/supervisor): runs only for `RECON_MISMATCH`/`DUPLICATE` exceptions. Checks the exception's payment against `ExpectedPayments` by `EndToEndId` (missing entry, amount/currency/client mismatch), looks for near-matches when there is no exact match (same client+currency with amount within tolerance, or a similar `EndToEndId`), and checks the payment's ledger entries/status for already-posted or double-posted core-banking activity. Emits a structured finding (match status, candidate matches, a proposed correction, and evidence ids) rather than free text. No IBAN comparison — `ExpectedPayment` has no IBAN field.
- New read-only MCP tool(s) in `Petra.Mcp` exposing `ExpectedPayments` lookup (exact `EndToEndId` match) and near-match search, so the reconciliation specialist can query them. No write tool is added anywhere.
- New **compliance reviewer specialist**, built as a self-contained service in **AutoGen** (not LangGraph) and called over HTTP from the supervisor. It runs after triage (and after reconciliation when reconciliation ran) and before `human_approval`. It checks: `POL-JURISDICTION` (a flagged-jurisdiction IBAN must result in escalation, and the recommendation's rationale must say so), the amount-limit policy (`POL-AMOUNT-LIMIT`), and that nothing in the run would skip human approval. It returns one of `pass` / `flags` / `block`, can only add flags or force escalation, and never rewrites the triage recommendation. On timeout or error it fails closed — the exception is escalated to a human rather than silently passed.
- `critique` inside the triage specialist is unchanged in behavior and scope (it judges the recommendation's own quality/grounding); compliance review is a separate, narrower, later check against policy, not a replacement for or duplicate of it.
- One OpenTelemetry span per agent (supervisor, triage, reconciliation, compliance reviewer), added alongside the existing per-node/per-tool/per-model spans, including across the HTTP call into the AutoGen service.
- Three new eval cases added to `agents/evals/cases.json`: one that requires a correct reconciliation finding, one the compliance reviewer must `block`, and one simulating the AutoGen service being unreachable (verifies the fail-closed escalation path). The existing 15 cases, `gate.py`'s thresholds, and the CI eval gate are otherwise unchanged.
- A new ADR recording why a supervisor-plus-specialists architecture (and the mixed-framework choice) was adopted.
- No change to the .NET approval endpoints, the Angular triage panel, or the FastAPI `/triage/{id}` request/response shape — the supervisor graph is invoked exactly where the single graph is invoked today, and the panel's existing poll-for-paused/finalized-state contract is preserved.

## Capabilities

### New Capabilities
- `triage-supervisor`: the top-level orchestration that dispatches to the triage specialist (and, conditionally, the reconciliation specialist) and the compliance reviewer specialist, and owns the single human-approval gate and finalize step for every exception.
- `payment-reconciliation-agent`: the read-only specialist that reconciles `RECON_MISMATCH`/`DUPLICATE` exceptions against `ExpectedPayments` and ledger/payment status and emits a structured finding, plus the read-only data access it needs.
- `compliance-review-agent`: the AutoGen-based policy compliance check that runs between the specialists and human approval, enforcing jurisdiction and amount-limit policy and failing closed on error.

### Modified Capabilities
_None — no capability specs exist yet in this project; nothing is being amended._

## Impact

- `agents/petra_assistant/graph.py`, `state.py`, `nodes/human_approval.py`, `nodes/finalize.py`: restructured into a supervisor graph plus a triage subgraph; `TriageState` gains optional fields for reconciliation and compliance-review results.
- New reconciliation node(s) under `agents/petra_assistant/nodes/` (or a new `agents/petra_assistant/reconciliation/` package).
- New self-contained AutoGen service (its own Python package/process, e.g. `agents/compliance_reviewer/`) plus an HTTP client used by the supervisor.
- `src/Petra.Mcp/Tools/` and `src/Petra.Mcp/Exceptions/`: new read-only tool(s) and a reader for `ExpectedPayments` lookup/near-match search.
- `agents/petra_assistant/telemetry/otel.py`: extended for per-agent spans, including propagation across the HTTP call to the AutoGen service.
- `agents/evals/cases.json`, `run_eval.py`, `gate.py`: three new cases; existing behavior and thresholds unchanged.
- `docs/adr/`: one new ADR.
- `CLAUDE.md`'s local setup commands: a new entry to run the AutoGen compliance-reviewer service natively, like every other local app service (`deploy/compose.yaml` holds only infra containers; containerizing it is a later, separate Sprint 6-style cutover, not part of this change).
- No changes to `Petra.Operations.Api`, `Petra.Ingestion.Api`, the Angular `TriagePanelComponent`, or the FastAPI `/triage/{id}` contract.
