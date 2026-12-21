# Proposal

## Why

`add-supervisor-specialist-agents` added a reconciliation specialist and a compliance-review specialist whose findings (`reconciliation_finding`, `compliance_verdict`, `compliance_flags`) flow into the triage graph's `human_approval` interrupt payload — but that change's own proposal explicitly scoped out touching the Angular triage panel or the FastAPI `/triage/{id}` response shape, to keep that change's diff contained. The result, confirmed by reading the actual code: the Approver deciding Approve/Reject today sees only the original single-graph signals (recommendation, confidence, rationale, citations, critique/escalated) and has no visibility into what the reconciliation or compliance specialists found, even though the system computed those findings specifically to inform this decision. A second, related gap: `agents/petra_assistant/api/main.py`'s `_summarize_invoke_result` (and the matching branch in `GET /triage/{id}`) hand-picks only `final_status` and `recommendation` once a run finalizes, so the three specialist fields are dropped even at the raw API level after a decision is made - there is no way to look back at a finalized case and see what reconciliation or compliance found. This leaves the two new specialists built in the prior change effectively invisible to the one audience (the human Operator/Approver) they exist to inform.

## What Changes

- In `agents/petra_assistant/api/main.py`, extend the `finalized` branch of both `_summarize_invoke_result` and `GET /triage/{exception_id}` to include `reconciliation_finding`, `compliance_verdict`, and `compliance_flags` alongside the existing `final_status`/`recommendation` fields, pulled from the same state dict those branches already read from (`result`/`snapshot.values`) - no new data plumbing, just stopping three already-present fields from being dropped.
- In `web/petra-ui/src/app/core/api/models.ts`, add `reconciliation_finding`, `compliance_verdict`, and `compliance_flags` to the `PendingApproval` interface, and add the same three fields (plus `recommendation`, which the finalized branch already exposes but the current `TriageStatus` finalized variant only partially types) to a finalized-state shape, matching exactly what the previous task adds to the wire format. New fields are optional/nullable where the Python side can omit them (e.g. `reconciliation_finding` is `null` for a DUPLICATE case with nothing to reconcile against).
- In `web/petra-ui/src/app/features/detail/triage-panel.component.html`, render the reconciliation finding (when present) and the compliance verdict/flags (when present) in both the paused (pending-decision) and finalized views, as purely informational sections alongside the existing recommendation/citations/critique display - **never** gating, disabling, or auto-selecting the Approve/Reject buttons based on `compliance_verdict`. A `"block"` verdict is visually prominent (the same way `escalated` already gets its own highlighted paragraph) but changes nothing about what the human can click; the decision stays entirely human-driven, consistent with this project's existing "no write tool, no auto-enforcement" design principle.
- Extend `triage-panel-view-model.spec.ts` and add FastAPI-side test coverage (`agents/tests/`) for the two finalized-branch changes, and Angular component/template tests for the new rendered sections (including the "fields absent/null" case, since not every case produces a reconciliation finding or a compliance flag).

## Capabilities

### New Capabilities

- `triage-decision-visibility`: the human reviewing a paused triage case, or auditing a finalized one, can see every specialist's finding (the original triage recommendation and citations, the reconciliation specialist's finding, and the compliance-review specialist's verdict/flags) - not just the original single-graph's output - without any of those findings gating or altering what decision the human can make.

### Modified Capabilities

None - `openspec list --specs` shows no existing specs in this project (nothing has been archived/synced into `openspec/specs/` yet), so there is no existing "triage panel" or "triage API" capability to modify. This proposal's new capability describes the full, previously-undocumented behavior this area should have, not a change to a documented one.

## Impact

- **`agents/petra_assistant/api/main.py`**: `_summarize_invoke_result`'s and `GET /triage/{exception_id}`'s finalized-branch response bodies gain three fields. No change to the paused-branch response (already carries the full interrupt payload) or to any graph/node code - `reconciliation_finding`/`compliance_verdict`/`compliance_flags` already exist in `TriageState` (`agents/petra_assistant/state.py`) and survive to the finalized state; this only stops the API layer from discarding them.
- **`web/petra-ui/src/app/core/api/models.ts`**: `PendingApproval` and the finalized `TriageStatus` variant gain the three fields.
- **`web/petra-ui/src/app/features/detail/triage-panel.component.html`** (and `.component.ts`/`triage-panel-view-model.ts` only if a template-only change can't express the new conditional rendering): two new informational sections, in both the paused and finalized views.
- **Tests**: `agents/tests/` gains coverage for the finalized-branch field additions; `triage-panel-view-model.spec.ts` and/or a new component spec gains coverage for rendering (and correctly omitting, when null/empty) the new sections.
- **No change** to `agents/petra_assistant/graph.py`, any node, the .NET approval endpoints, or the Kafka resume path - this is purely "stop dropping data that already exists" on both the API and UI sides.
