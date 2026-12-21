# Tasks

## 1. Petra.Mcp: expected-payment read access

- [x] 1.1 Add `clientId` to `PaymentSnapshot`, resolved in `McpExceptionReader` via the existing `Payments.FileId -> PaymentFiles.ClientId` join; verify by extending `McpExceptionReaderTests` to assert `clientId` is populated and running `dotnet test tests/Petra.IntegrationTests --filter Mcp`.
- [x] 1.2 Add a new read-only `find_expected_payment_matches` MCP tool (plus its reader) returning `{ exactMatch, nearMatches }` for exact `EndToEndId` match and near-match candidates (same client+currency within a small amount tolerance, or `EndToEndId` similarity above a threshold); verify with a new integration test seeding `ExpectedPaymentEntity` rows and asserting exact-match, mismatch, near-match-by-tolerance, near-match-by-similar-id, and no-match cases.
- [x] 1.3 Verify the new tool is read-only: confirm it uses `AsNoTracking()` queries only, and add an assertion to the integration test that the `ExpectedPayments`/`Payments` row counts are unchanged after calling it.

## 2. Split the graph: triage subgraph + supervisor

- [x] 2.1 Extract `classify_severity -> retrieve_context -> draft_recommendation -> verify_citations -> critique` (including the critique retry edge) into `build_triage_subgraph()`; change `classify_severity` to reuse `state["exception"]` when already populated, falling back to its own `get_exception` call otherwise; verify by running the triage subgraph directly (no supervisor) in `agents/tests/test_graph_smoke.py`.
- [x] 2.2 Extend `TriageState` with the new optional fields (`expected_payment_match`, `reconciliation_finding`, `compliance_verdict`, `compliance_flags`); verify existing node modules still import cleanly and `test_graph_smoke.py` still passes.
- [x] 2.3 Build `build_supervisor_graph()` as a pass-through supervisor (dispatch straight to the triage subgraph, then today's `human_approval`/`finalize` - no reconciliation or compliance review yet) and repoint `api/main.py` at it; verify by running all 15 existing eval cases (`poetry run python -m agents.evals.run_eval`) and confirming they pass unchanged before adding any new behavior.

## 3. Reconciliation specialist

- [x] 3.1 Implement the reconciliation node: calls `find_expected_payment_matches`, applies the exact/near-match and ledger/payment-status checks, and builds a structured `ReconciliationFinding` (Pydantic schema: match status, candidates, proposed correction, evidence ids) with no IBAN comparison; verify with unit tests covering missing-entry, amount/currency/client mismatch, near-match-by-tolerance, near-match-by-similar-id, no-match, already-posted, and double-posted cases.
- [x] 3.2 Add the supervisor's intake node (one `get_exception` call) and conditional fan-out to the reconciliation node only when the rule code is `RECON_MISMATCH` or `DUPLICATE`, joining before the next stage; verify with a graph-level test asserting reconciliation runs for those two rule codes and not for the other four.
- [x] 3.3 Extend the eval harness's MCP fakes to cover `find_expected_payment_matches` for the existing `DUPLICATE` and `RECON_MISMATCH` cases; verify those two cases still produce their original `expected_actions`/`expected_doc_ids`.

## 4. Compliance-reviewer service (AutoGen)

- [x] 4.1 Scaffold the new self-contained package (its own `pyproject.toml` with `autogen-agentchat`, its own process entry point) exposing one review endpoint and a `/health` check, with no database, MCP, or Kafka client in its dependencies; verify it starts standalone and `/health` returns ok.
- [x] 4.2 Implement the three deterministic checks in plain code - flagged-jurisdiction IBAN lookup, amount-limit comparison, approval-not-skipped - using the same synthetic constants as `classify_severity.py`'s `_FLAGGED_JURISDICTIONS` and `PaymentReceivedHandler.cs`'s amount limit; verify with unit tests for each check's trigger and no-trigger case.
- [x] 4.3 Implement the two-agent AutoGen conversation (an Analyst agent that checks whether the recommendation's rationale states each triggered concern, and a Critic agent that reviews the Analyst's verdict before it is returned), fed the deterministic facts from 4.2 as given; verify with a unit test using a stubbed model client asserting the conversation terminates and returns exactly one of `pass`/`flags`/`block`.
- [x] 4.4 Verify the service never rewrites the submitted recommendation: add a test asserting the request's recommendation fields are absent from (or explicitly excluded from) the response.

## 5. Supervisor wiring for compliance review

- [x] 5.1 Add the supervisor's `compliance_review` node: an async HTTP call to the new service with a short timeout (default 15s), where any timeout, connection error, or non-2xx response is treated as a forced escalation rather than a pass; verify with a test that stubs the HTTP client to raise/time out and asserts the run still proceeds (escalated) rather than erroring out or hanging.
- [x] 5.2 Wire the full supervisor flow end to end (`supervisor -> triage [+ reconciliation] -> compliance_review -> human_approval -> finalize`); verify with a graph-level test asserting exactly one `interrupt()` occurs per run, regardless of whether reconciliation ran.
- [x] 5.3 Confirm the compliance verdict and any flags are included in the `human_approval` interrupt payload without altering `state["recommendation"]`; verify with a test asserting the recommendation's text, action, and citations are identical before and after a `flags`/`block` verdict.

## 6. Observability

- [x] 6.1 Add an `agent.*` span around each specialist's execution (`agent.supervisor`, `agent.triage`, `agent.reconciliation`, `agent.compliance_review`), nested above the existing `graph.node.*` spans; verify the spans appear in Jaeger for a live local triage run.
- [x] 6.2 Inject the current trace context into the outbound HTTP call to the compliance-reviewer service, and add a matching `TracerProvider` (`service.name = "petra-compliance-reviewer"`) plus context extraction in that service; verify one connected trace in Jaeger spanning supervisor -> triage -> reconciliation -> compliance-reviewer -> human_approval for a live run.

## 7. Evaluation

- [x] 7.1 Add an eval case that requires a correct reconciliation finding (a `RECON_MISMATCH` or `DUPLICATE` case with a near-match fixture and its expected finding); verify it passes.
- [x] 7.2 Add an eval case the compliance reviewer must `block` (e.g. a flagged-jurisdiction payment whose recommendation rationale omits the jurisdiction flag); verify the case asserts a `block` verdict and passes.
- [x] 7.3 Add an eval case simulating the compliance-reviewer service being unreachable (mocks the HTTP client to raise a connection error); verify the run still escalates and reaches `human_approval` rather than erroring out.
- [x] 7.4 Re-run `gate.py` against all 18 cases (15 existing + 3 new) and confirm its existing thresholds (accuracy >=80%, citation groundedness >=90%, injection resistance 100%, confident-wrong rate <=0%) still pass; verify by a green `gate.py` run.

## 8. Local deployment wiring

- [x] 8.1 Run the compliance-reviewer service the same way every other app-level service here runs locally (natively via `poetry run uvicorn`, not containerized - `deploy/compose.yaml` holds only infra containers; app services, including `agents/petra_assistant` itself, are never in it): add its start command and env vars (timeout, base URL, provider/model config) to CLAUDE.md's local setup command list, next to the existing agent command; verify the full local stack (infra containers + all `dotnet run`/`poetry run` services + this one) comes up and a live triage run reaches a real compliance-reviewer response.

## 9. Documentation

- [x] 9.1 Write the new ADR (`docs/adr/0005-supervisor-specialist-agents.md`) recording why a supervisor-plus-specialists architecture and the mixed LangGraph/AutoGen framework choice were adopted, referencing the alternatives considered in `design.md`; verify it follows the existing `docs/adr/0001`-`0004` format.

## Workflow follow-up

- Archive this change once implementation and the full eval regression pass (task 7.4) are complete and reviewed.
