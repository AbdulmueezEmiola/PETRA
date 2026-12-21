# Proposal

## Why

`add-supervisor-specialist-agents` added a new local service,
`agents/compliance_reviewer` (its own Poetry project, run with
`poetry run uvicorn compliance_reviewer.api:app --port 8100`), documented in
CLAUDE.md's local setup commands and in its own README. The repo's VS Code
task runner (`.vscode/tasks.json`, one directory above `petra/`) has one
task per other local service plus a `petra: run everything` composite task,
but was never updated for this new service - running "everything" from
VS Code still leaves the compliance reviewer un-started, so a live triage
run through that task silently falls back to its fail-closed
(`COMPLIANCE_REVIEWER_UNAVAILABLE`) path instead of exercising the real
AutoGen conversation.

## What Changes

- Add a `petra: run compliance reviewer` background task to
  `.vscode/tasks.json`, matching the existing per-service task shape
  (`isBackground: true`, a `problemMatcher` whose `background.endsPattern`
  recognizes the service's own startup log line, same `dedicated`/`petra`
  presentation group as every other service task).
- Add it to `petra: run everything`'s `dependsOn` list, after the other
  Poetry-based service (`petra: run agent service`), so it starts
  alongside the rest of the stack.
- No change to any other task, and no change to what `petra: compose up`
  starts - `deploy/compose.yaml` holds only infra containers; the
  compliance-reviewer service runs natively, like every other local
  app-level service, which is exactly why it needs its own task here
  rather than a compose entry.

## Capabilities

### New Capabilities

None - this is a local development-tooling change (a VS Code task), not a
system capability. No spec-level behavior changes.

### Modified Capabilities

None.

## Impact

- `.vscode/tasks.json` (**one directory above `petra/`, outside this
  OpenSpec root's own tree** - `/Users/abdulmueezemiola/repos/PETRA/.vscode/tasks.json`):
  one new task, and one new entry in `petra: run everything`'s `dependsOn`.
- No application code, API, or dependency changes. Nothing in `petra/`
  itself changes.
