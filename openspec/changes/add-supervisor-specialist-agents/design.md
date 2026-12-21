# Design

## Context

See `proposal.md` - Why for motivation. Relevant current state:

- `agents/petra_assistant/graph.py` builds one `StateGraph` over a single flat `TriageState` (TypedDict) running `classify_severity → retrieve_context → draft_recommendation → verify_citations → critique → human_approval(interrupt) → finalize`. `api/main.py` compiles this one graph and exposes it as `POST/GET /triage/{exception_id}`, summarizing result/state into `{status: in_progress|paused|finalized, ...}`. The Angular `TriagePanelComponent` and `agents/evals/run_eval.py` both depend on that flat shape.
- `classify_severity` already computes a deterministic `data_sensitive` flag from a synthetic flagged-jurisdiction IBAN-country list (`_FLAGGED_JURISDICTIONS` in `nodes/classify_severity.py`) and forces severity to Critical when set. The policy corpus already has `POL-JURISDICTION`, `POL-AMOUNT-LIMIT`, and `POL-RECON` docs.
- `Petra.Mcp`'s `get_exception` tool already returns the payment and its ledger entries (`ExceptionSnapshot`/`PaymentSnapshot`/`LedgerEntrySnapshot`) but no `ExpectedPayments` data and no client id. `ExpectedPaymentEntity` (SQL) has `ClientId`, `EndToEndId`, `Amount`, `Currency` - no IBAN. The domain's `RuleContext.ExpectedPayments` (used by `ReconMismatchRule`) is a narrower record with no `ClientId`.
- A payment's client is not on `Payment`/`PaymentEntity` at all - it is only reachable via `PaymentEntity.FileId → PaymentFileEntity.ClientId` (the same join `ExceptionQueryService` already uses for its `fileId` filter, per CLAUDE.md §6).
- `RuleContext.AmountLimit` is a single hardcoded global value (`10_000m` in `PaymentReceivedHandler.cs`), not per-client, despite that being an easy assumption to make from the rule's name.
- `agents/evals/cases.json` has 15 cases including one `DUPLICATE` and one `RECON_MISMATCH` case (one per rule code's "clear-cut outcome"); these two will newly go through the reconciliation specialist once it exists, so the eval harness's MCP fakes need to cover the new tool, not just the three that exist today.
- `telemetry/otel.py` gives every graph node, MCP tool call, and model call its own span in one `petra-assistant` service, exported to Jaeger. Sprint 6 Phase D already propagates a W3C `traceparent` across the .NET services via Kafka headers and into the agent's Kafka-resume span (`Petra.Infrastructure.Telemetry.OtelSetup`, `KafkaTraceContext`) - the same propagation idiom extends naturally to an HTTP call.

## Goals / Non-Goals

**Goals:**
- Keep the triage specialist's existing behavior and the FastAPI/Angular/eval external contracts unchanged while moving `human_approval`/`finalize` to a new supervisor.
- Make reconciliation and compliance review genuinely useful (real data checks against `ExpectedPayments`/ledger, real policy enforcement), not cosmetic additions.
- Make the AutoGen service a real second framework, not a single deterministic function with an AutoGen label on it.
- Keep the "no write tool anywhere" invariant intact for both new specialists.

**Non-Goals:**
- Changing `ReconMismatchRule`, `DuplicateRule`, or any other `Petra.Domain` rule's own exception-raising logic. The reconciliation specialist is a post-hoc, read-only check run during triage, not a change to when/why an exception is raised.
- Making the amount limit or jurisdiction list actually per-client or configurable from the database. Both stay the same synthetic, hardcoded values used elsewhere in the codebase today; only exposing them to the new compliance-reviewer service is new.
- Deploying the new service to Azure/AKS. This change is scoped to local wiring - run the same way every other app-level service in this project runs locally (natively via `poetry run uvicorn`; `compose.yaml` holds only infra containers, never app services - see tasks.md 8.1's correction from this change's initial, inconsistent assumption that it would be containerized there). Cutover to a real container + K8s manifest follows the same pattern as every other Sprint 6 service later, as its own separate work.
- A cross-encoder reranker, a neural embedding upgrade for semantic memory, or Entra ID - all already tracked as separate, named deferrals elsewhere in this project.

## Decisions

### 1. Split the graph via LangGraph subgraph composition, not a rewrite
Compile today's five triage nodes (`classify_severity` through `critique`, including the retry edge) as their own `StateGraph`, added as a single node inside a new supervisor `StateGraph`. Both share the same `TriageState` schema (extended with new optional keys: `expected_payment_match`, `reconciliation_finding`, `compliance_verdict`, `compliance_flags`) - a true superset, not a nested sub-object per agent.
**Why:** a shared flat schema means `api/main.py`'s `_summarize_invoke_result`, the Angular panel's polling, and `run_eval.py`'s assertions keep reading `result["recommendation"]`/`result["final_status"]` exactly as before; only the supervisor's own new fields are additive.
**Alternative considered:** nest each specialist's output under its own key (`state["triage"]`, `state["reconciliation"]`). Rejected - it would ripple into the Angular panel and the eval harness for no behavioral benefit, and the proposal explicitly rules out changing either.

### 2. The supervisor fetches the exception once; `classify_severity` reuses it
The supervisor's entry node calls `get_exception` (the existing, unchanged MCP tool) to learn the rule code before deciding whether to dispatch reconciliation. `classify_severity` is changed to reuse `state["exception"]` when the supervisor already populated it, and only calls `get_exception` itself when invoked without a supervisor (keeps `tests/test_graph_smoke.py`-style direct triage-subgraph tests working without a supervisor in front of them).
**Why:** the supervisor's dispatch decision (spec: `triage-supervisor` → "Conditional reconciliation dispatch") needs the rule code *before* fan-out, and a second redundant `get_exception` call would double MCP/tracing noise for every run.
**Alternative considered:** always dispatch reconciliation and have it self-filter by rule code internally. Rejected - it fails the spec's "the reconciliation specialist does not run for that exception" requirement (a no-op run is still a run) and wastes a step on 5 of 6 rule codes.

### 3. Reconciliation is deterministic, not an LLM call
The reconciliation specialist is a plain async LangGraph node with no model call: it calls the new MCP tool, applies exact/near-match logic and a string-similarity check (e.g. normalized Levenshtein ratio) for "similar EndToEndId" in code, and builds the structured finding (a Pydantic model, mirroring `tools/schemas.py`'s existing pattern) directly from that.
**Why:** the task is numeric/structural matching against a handful of rows, exactly the kind of thing this project's own `verify_citations` principle says shouldn't be left to an LLM's judgment when code can check it exactly; it also keeps the finding fully deterministic and trivially testable in evals.
**Alternative considered:** have the LLM draft the "proposed correction" text from the matched candidates. Rejected for this change - the structured fields (match status, candidates, evidence ids) are the part that matters for the human reviewer and compliance check; free-text framing adds hallucination surface for no behavioral gain. (A short LLM-authored summary of an already-deterministic finding is a reasonable later enhancement, not required here.)

### 4. One new combined MCP tool, plus `ClientId` added to `PaymentSnapshot`
Add `clientId` to `PaymentSnapshot` (resolved via the existing `Payments.FileId → PaymentFiles.ClientId` join inside `McpExceptionReader`) and one new read-only tool, `find_expected_payment_matches(endToEndId, clientId, currency, amount)`, returning `{ exactMatch: {...} | null, nearMatches: [...] }` in a single round trip.
**Why:** the reconciliation node already has `endToEndId`/`currency`/`amount` from `state["exception"]`; adding `clientId` to the same snapshot avoids a second lookup, and one combined tool call (vs. separate exact/near-match tools) keeps the MCP surface small and the tracing readable (one `execute_tool` span instead of two per run).
**Alternative considered:** a generic `query_expected_payments(filter)` tool. Rejected - too close to letting the agent run arbitrary queries against SQL, which cuts against this project's explicit read-only-and-narrow MCP tool design.

### 5. Compliance reviewer: AutoGen for the judgment call, code for the facts
The service is a small, separate Python package/process (its own `pyproject.toml`, container, FastAPI-or-equivalent HTTP shell) exposing one endpoint. Before any agent runs, the service computes the three deterministic facts in plain code from the request payload: is the IBAN country flagged, does the amount exceed the limit, does anything in the submitted state skip approval. Those facts are then handed, as given, to a two-agent AutoGen conversation (`autogen-agentchat`: an "Analyst" `AssistantAgent` that checks whether the recommendation's rationale text actually states each triggered concern, and a "Critic" agent that reviews the Analyst's verdict for internal consistency before the service returns it) - the one part of this check that is genuinely a judgment call over free text, not a lookup. The agents are told the computed facts as ground truth; they are never asked to recompute the IBAN lookup or the amount comparison themselves.
**Why:** this is the same split this project already applies elsewhere (`classify_severity` treats its deterministic jurisdiction signal as authoritative, not a suggestion) - LLMs judge the one thing that is actually ambiguous (does this rationale say what it needs to say), and code decides everything that has an exact answer. It also makes this a real AutoGen deliverable (a genuine two-agent conversation with a termination condition) rather than a deterministic function with a framework label on it.
**Alternative considered:** run all three checks through the AutoGen agents. Rejected - asking an LLM to re-derive an IBAN-country lookup or a numeric comparison it could get wrong, when code can check it exactly, repeats a mistake this project has already explicitly designed around.

### 6. Compliance reviewer is self-contained: no MCP, no shared code with `petra_assistant`
The supervisor's `compliance_review` node sends everything the service needs in the request body (the exception's rule code and payment fields, the triage recommendation's action/rationale/confidence, and - only because the service has no MCP access of its own - the flagged-jurisdiction list and amount limit as request fields, sourced from the same constants `classify_severity.py` and `PaymentReceivedHandler.cs` already use). The service has no database, MCP, or Kafka access.
**Why:** matches the proposal's "self-contained" requirement directly and keeps the blast radius of a second framework/process to zero additional infrastructure access - its only inputs are what one HTTP request carries, and its only output is a verdict plus flags.
**Trade-off accepted:** the flagged-jurisdiction list and amount limit now exist as separately-maintained constants in three places (`classify_severity.py`, `PaymentReceivedHandler.cs`, and this service). See Risks.

### 7. Fail-closed over HTTP: timeout escalates, never passes
The supervisor's HTTP client (async, with a short timeout - default 15s, well under the existing `PETRA_PROVIDER_TIMEOUT_SECONDS` 60s default, since this call has no model inference on PETRA's side of the wire) treats any exception (connection error, timeout, non-2xx) as a forced escalation, identical in effect to a `block` verdict, and still proceeds to `human_approval` rather than retrying indefinitely or finalizing without a decision.
**Why:** directly implements the proposal's and `compliance-review-agent` spec's fail-closed requirement; mirrors `fallback_provider.py`'s existing timeout-driven failover pattern already in this codebase.

### 8. Per-agent tracing via one more span layer, propagated over HTTP
Add an `agent.{name}` span (`agent.supervisor`, `agent.triage`, `agent.reconciliation`, `agent.compliance_review`) wrapping each specialist's full run, nested above the existing `graph.node.*` spans. For the HTTP call into the compliance-reviewer service, the supervisor injects the current trace context into the outbound request headers (`opentelemetry.propagate.inject`) and the service - running its own `TracerProvider` (`service.name = "petra-compliance-reviewer"`) exporting to the same Jaeger container - extracts it (`opentelemetry.propagate.extract`) to continue the same trace rather than rooting a new one.
**Why:** this is the same cross-process propagation idiom Sprint 6 Phase D already established for Kafka headers (`KafkaTraceContext`) and `kafka_resume.py`; reusing it over HTTP keeps "one trace spanning the whole run" true even with a second framework and process in the path.

## Risks / Trade-offs

- **[Risk]** Synthetic flagged-jurisdiction list and amount limit now exist in three independently-maintained places (two Python, one C#) → **Mitigation:** documented explicitly in the new ADR and in a short comment at each of the three definitions; the jurisdiction eval case (existing) and the new compliance-block eval case both exercise this path, so drift shows up as a failing eval rather than silently.
- **[Risk]** Adding a network hop (HTTP to a separate AutoGen process) before every `human_approval` increases latency and adds a new failure mode → **Mitigation:** reconciliation runs in parallel with triage rather than after it, so only the compliance-review hop sits on the critical path; a short timeout plus the fail-closed rule (Decision 7) bounds the worst case to "escalate promptly" rather than "hang."
- **[Risk]** Fuzzy `EndToEndId` matching can surface an unrelated payment as a "near match" (false positive) → **Mitigation:** the finding always carries evidence ids and is presented as a candidate only; nothing acts on it automatically, and the human approver sees the same evidence the finding is based on.
- **[Risk]** The two existing eval cases for `DUPLICATE`/`RECON_MISMATCH` will now run through the new reconciliation node, which the eval harness does not yet fake → **Mitigation:** extend the harness's MCP fakes to cover `find_expected_payment_matches` (tasks.md); re-run `gate.py` against all 15 existing + 3 new cases as an explicit acceptance step before considering this change done.
- **[Risk]** A second framework (AutoGen) and process adds real operational surface (its own dependency tree, process, health check) for one narrow check → **Mitigation:** accepted deliberately - the proposal's explicit goal is demonstrating a second framework, not minimizing process count; the service's narrow, stateless, no-infrastructure-access design (Decision 6) keeps that surface small.

## Migration Plan

No data migration (no new tables; the MCP tool is read-only over existing `ExpectedPayments`). Suggested build order, each independently testable:
1. Add `clientId` to `PaymentSnapshot`/`McpExceptionReader` and the new `find_expected_payment_matches` MCP tool; test against the existing seed data (`ACME`/`INV-1001`/`INV-1002`).
2. Split `graph.py` into the triage subgraph and a new (currently pass-through) supervisor graph; repoint `api/main.py` at the supervisor; confirm the 15 existing evals still pass unchanged before adding anything new.
3. Add the reconciliation node and its conditional dispatch; extend the eval harness's fakes; re-run evals (the `DUPLICATE`/`RECON_MISMATCH` cases now exercise it).
4. Build the compliance-reviewer service as its own package with its health check, run natively like every other local service; wire the supervisor's HTTP call, timeout, and fail-closed handling.
5. Add the per-agent OTel spans and HTTP trace propagation; verify one connected trace in Jaeger across supervisor → triage → reconciliation → compliance-reviewer → human_approval.
6. Add the 3 new eval cases and confirm `gate.py`'s existing thresholds still pass with all 18 cases.
7. Write the ADR.

**Rollback:** this is local-only (no Azure deployment yet for this feature), so rollback is a plain revert of the graph/API changes and stopping the new service - no data to roll back.
