# Proposal

## Why

`close-ci-eval-gate-gaps` (tasks 3.1-3.3) scoped the whole pipeline's `pr:` trigger to `paths: include: [agents/*, pipelines/azure-pipelines.yml]`, so a pull request touching neither doesn't queue a run at all - deliberately, to stop unrelated PRs from spending the Gemini-backed eval gate's quota. Verifying that live against the real Azure DevOps project surfaced two things that change didn't account for: (1) `JenkinsContractGate`'s `WaitForJenkins` job has no branch-scoping condition, so when a PR *does* trigger a run, it polls GitHub for a Jenkins status that Jenkins - which only ever builds `master` via `pollSCM`, with no PR-ref fetch configured - will never post, and the job hangs until either a 15-minute timeout fails it or the PR is closed and the run is cancelled (observed directly: the verification PR's `WaitForJenkins` check-run shows `cancelled`); and (2) scoping the *entire pipeline trigger* by path means a PR that changes only `.NET` or Angular code gets zero CI coverage before merge - no `dotnet test`, no gitleaks, no Semgrep - since none of those jobs run unless the PR happens to also touch `agents/**`. Pipeline coverage on a PR and Gemini-quota cost control are two different concerns that the current design conflates into one trigger-level path filter.

## What Changes

- Drop the `pr:` trigger's `paths:` filter so every pull request against `master` queues a run, regardless of what it changes.
- Add an explicit branch-scoping `condition:` to the `JenkinsContractGate` stage (matching the pattern `BuildAndPushImages` already uses on `Build.SourceBranch`) so it - and, via its existing dependency chain, `BuildAndPushImages` and `UpdateGitOps` - never runs for a PR-triggered build, only for a push to `master`. This fixes the hang/cancel behavior observed on the verification PR, not just reduces how often it's hit.
- Move the Gemini eval-gate step's cost-control path check out of the trigger and into the `AgentTests` job itself: a script step computes, for a PR-triggered run, whether the PR's changed files include `agents/**` or `pipelines/azure-pipelines.yml` (via `git diff` against the PR's target branch), and the eval-gate step's own `condition:` runs unconditionally on a push to `master` and only when that check is true on a PR.
- Document the resulting shape - every PR gets `Security` + `BuildAndTest` (including the agent's pytest smoke tests), the Gemini eval-gate step within `BuildAndTest` runs only when the PR touches the agent or the pipeline file, and `JenkinsContractGate`/`BuildAndPushImages`/`UpdateGitOps` are master-only - in `pipelines/README.md`.

## Capabilities

### New Capabilities

- `ci-pr-validation`: which Azure Pipelines stages run for a pull-request-triggered build, as distinct from a push-to-`master` build - `Security` and `BuildAndTest` run for every PR; `JenkinsContractGate`, `BuildAndPushImages`, and `UpdateGitOps` run only for a push to `master`.

### Modified Capabilities

- `ci-eval-gate`: adds a requirement that the eval-gate step's agent-relevance check is evaluated per-run inside the `AgentTests` job (a diff against the PR's target branch) rather than by the pipeline's trigger-level path filter, so it no longer determines whether the rest of the pipeline runs at all.

## Impact

- **`pipelines/azure-pipelines.yml`**: remove the `pr:` block's `paths:` filter; add a `condition:` to `JenkinsContractGate`; add a changed-paths-detection step and a `condition:` on the eval-gate step inside `AgentTests`.
- **`pipelines/README.md`**: replace the current "a PR that touches neither doesn't queue a build at all" description with the new per-stage shape, and document the Jenkins-gate PR limitation this change fixes.
- **Supersedes `close-ci-eval-gate-gaps` tasks 3.1-3.3** and that change's (still unarchived) `ci-eval-gate` spec delta's "Eval gate runs only for agent-relevant triggers" requirement, which scoped the whole trigger by path. That requirement needs to be dropped from `close-ci-eval-gate-gaps` before either change archives, so the main `ci-eval-gate` spec doesn't end up with two conflicting descriptions of how the gate is scoped - tracked as a task below rather than silently left for archive time.
- **No `.NET`, Angular, or agent-graph application code changes** - this is pipeline-definition and documentation only.
- **Cost**: unchanged from the rationale already established in `close-ci-eval-gate-gaps` - Gemini is still only called for `master` pushes and agent/pipeline-touching PRs. `dotnet test` and the security scanners now run on more PRs than before (every PR, not just agent-touching ones), which costs Microsoft-hosted Azure Pipelines minutes, not model-provider quota; still within the free 1,800 min/month tier for a project at this size (CLAUDE.md §6).
