# ADR 0005: Supervisor plus specialist agents, LangGraph and AutoGen mixed

## Context

Sprint 5 Phase 1-4 built one `StateGraph` over a single flat `TriageState`:
`classify_severity → retrieve_context → draft_recommendation →
verify_citations → critique → human_approval(interrupt) → finalize`. It
drafts a recommendation and pauses for a human decision, but it only ever
does one kind of work (triage) and only ever uses one framework.

Two gaps followed from that:

- Reconciliation - checking a payment against `ExpectedPayments` and its own
  ledger, independent of what the triage model drafts - had nowhere to live
  except as more text pasted into the same prompt, even though it is a
  numeric/structural check code can do exactly.
- Nothing enforced policy on the recommendation itself after triage decided
  it. `critique` judges the recommendation's own quality and grounding, but
  nothing checks "does this specific rationale satisfy a flagged-
  jurisdiction/amount-limit policy requirement," and the project's own
  portfolio goal (demonstrating multi-agent orchestration, not just one
  bigger graph) had no second framework anywhere in it.

## Decision

Split the single graph into a supervisor plus three specialists:

```
supervisor -> triage (+ reconciliation, in parallel, only for
              RECON_MISMATCH/DUPLICATE) -> compliance_review ->
              human_approval(interrupt) -> finalize
```

- **Triage** is the original five nodes, compiled as a LangGraph subgraph
  and added as one node inside the new supervisor graph, sharing the same
  flat `TriageState` schema (extended with optional keys, not nested
  per-agent sub-objects) so every existing external contract - the FastAPI
  `/triage/{id}` response shape, the Angular triage panel, the eval
  harness's assertions - keeps working unchanged.
- **Reconciliation** is a new, fully deterministic LangGraph node (no model
  call): it calls a new read-only MCP tool,
  `find_expected_payment_matches`, and builds a structured finding in code
  (exact/near-match logic, a Levenshtein-based `EndToEndId` similarity
  check, ledger-posting status) - the same "code checks what it can check
  exactly" principle `verify_citations` already applies to citations.
- **Compliance review** is a new, separate self-contained service, built in
  **AutoGen** rather than LangGraph, deliberately: it has its own
  `pyproject.toml`, its own process, no database/MCP/Kafka access of its
  own, and the supervisor calls it over HTTP with everything it needs in
  the request body. Inside it, the three checks that have an exact answer
  (flagged-jurisdiction IBAN, amount-limit comparison, approval-not-skipped)
  are plain code, not a model call; only the one genuinely ambiguous
  judgment - does the recommendation's own rationale text actually state
  each triggered concern - goes through a two-agent AutoGen
  `RoundRobinGroupChat` (an Analyst and a Critic). It can only add flags or
  force a `block`; it never rewrites the recommendation it was given, and
  any timeout/connection error/non-2xx response is treated as a forced
  escalation, never a pass.
- The supervisor owns the **only** `human_approval` interrupt and the only
  `finalize` step, regardless of which specialists ran - reconciliation and
  compliance review can only add information and flags for the human to
  see, never a second approval gate and never a silent auto-resolution.

## Consequences

- One new MCP tool (`find_expected_payment_matches`) and one new field
  (`clientId`) on `PaymentSnapshot`, both read-only; no new write surface
  anywhere in either new specialist.
- Two frameworks now genuinely coexist in one run: LangGraph orchestrates
  supervisor/triage/reconciliation, AutoGen runs the compliance-reviewer's
  own two-agent conversation - a real second-framework deliverable, not a
  deterministic function with an AutoGen label on it.
- The flagged-jurisdiction list and amount-limit constant now exist in
  three independently-maintained places (two Python - `classify_severity.py`
  reused by the supervisor's `compliance_review` node, which sends the list
  to the service over HTTP, so only the amount limit is a true second
  Python copy - and one C#, `PaymentReceivedHandler.cs`). Accepted; the
  jurisdiction and compliance-block eval cases exercise this path, so drift
  shows up as a failing eval rather than silently.
- The triage subgraph shares `TriageState`'s full flat schema with the
  supervisor, so its compiled output includes every channel, not just the
  ones its own nodes write. Discovered live (re-invoking the same thread
  after reconciliation had already written `reconciliation_finding` once
  raised `InvalidUpdateError` - two nodes writing one channel in the same
  fan-out step): the triage node's wrapper now filters its output to
  exactly the keys triage's own nodes populate before returning it as a
  graph update, so a re-run on an existing thread never collides with
  reconciliation's write to the same step.
- The compliance-reviewer service runs natively, like every other local
  app-level service here (`deploy/compose.yaml` holds only infra
  containers) - not containerized for local dev. Containerizing it for the
  Sprint 6 K8s/Argo CD path is separate, later work, the same as every
  other service's cutover.
- A new `agent.*` OTel span layer (`agent.supervisor`, `agent.triage`,
  `agent.reconciliation`, `agent.compliance_review`) nests above the
  existing `graph.node.*` spans; the HTTP call into the compliance-reviewer
  service carries a W3C `traceparent` header (same propagation idiom as
  Sprint 6 Phase D's Kafka headers), so one trace in Jaeger spans both
  processes - verified live, including the AutoGen conversation's own
  internal spans showing up nested inside it.
- Interview answer: "A supervisor owns the one human gate; specialists can
  only add information or force escalation, never resolve anything or add
  a second gate - that's the concrete answer to how a multi-agent system
  stays safe as it grows."
