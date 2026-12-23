# Tasks

## 1. Widen the PR trigger, stop downstream stages running on a PR

- [x] 1.1 Remove the `paths:` block under `pr:` in `pipelines/azure-pipelines.yml`, leaving `pr: branches: include: [master]` so every pull request queues a run regardless of changed paths. Verify with `python3 -c "import yaml; yaml.safe_load(open('pipelines/azure-pipelines.yml'))"`.
- [x] 1.2 Add `condition: and(succeeded(), eq(variables['Build.SourceBranch'], 'refs/heads/master'))` to the `JenkinsContractGate` stage, matching the existing pattern on `BuildAndPushImages`. Verify with the same YAML parse check, and by confirming the condition line is scoped to the `JenkinsContractGate` stage, not a job inside it.

## 2. Move the eval-gate's path check into the AgentTests job

- [x] 2.1 Add a script step to the `AgentTests` job, before the eval-gate step, that: for a push build (`Build.Reason` not `PullRequest`), sets an output variable `agentsChanged=true` without running `git diff`; for a PR build, runs `git diff --name-only origin/$(System.PullRequest.TargetBranch)...HEAD` (fetching the target branch first if needed) and sets `agentsChanged=true` only if the diff includes a path under `agents/` or `pipelines/azure-pipelines.yml`, else `false`, via `##vso[task.setvariable variable=agentsChanged;isOutput=true]`. Verify with the same YAML parse check, and by running the step's shell logic standalone against a local `git diff` on a throwaway branch to confirm the grep pattern matches `agents/` paths and the pipeline file, and excludes everything else.
- [x] 2.2 Add `condition: eq(variables['DetectAgentsChange.agentsChanged'], 'true')` (using whichever step name 2.1 is given) to the existing Gemini eval-gate step, replacing its current unconditional run. Verify with the same YAML parse check, and by confirming the step name reference matches 2.1's actual step name exactly.
- [x] 2.3 Confirm the `AgentTests` job's pytest steps (agent + compliance-reviewer smoke tests) and the "Ensure an eval-report file exists to publish" / `PublishPipelineArtifact@1` steps have no new condition added - they must still run (or still publish a placeholder) regardless of 2.1-2.2's outcome, same as today. Verify by reading the job's steps in order against `design.md`'s Decisions section.

## 3. Documentation

- [x] 3.1 Rewrite `pipelines/README.md`'s description of PR-trigger behavior (the "a PR that touches neither doesn't queue a build at all" paragraph) to describe the new shape: every PR runs `Security` + `BuildAndTest`; the eval-gate step within `AgentTests` runs only when the PR's diff touches `agents/**` or the pipeline file; `JenkinsContractGate`, `BuildAndPushImages`, and `UpdateGitOps` run only for a push to `master`. Verify by reading the updated section against the YAML.
- [x] 3.2 Add a short note to `pipelines/README.md` documenting the `JenkinsContractGate` PR-hang issue this change fixes (Jenkins only builds `master`, so the stage must not run on a PR at all), so a future reader understands why that stage is conditioned rather than assuming it's an oversight. Verify by reading the note against `design.md`'s Context section.

## 4. Real-pipeline verification

- [ ] 4.1 Open a throwaway PR touching only an unrelated path (e.g. a `CLAUDE.md`-only change, mirroring `close-ci-eval-gate-gaps`'s own verification PRs) against the real Azure DevOps project. Confirm via `gh api repos/AbdulmueezEmiola/PETRA/commits/<sha>/check-runs`: `Security` (Gitleaks, Semgrep) and `BuildAndTest` (`DotNet`, `AgentTests`) check-runs exist and succeed; no `JenkinsContractGate`/`BuildAndPushImages`/`UpdateGitOps` check-run appears; the `AgentTests` job's log shows the eval-gate step skipped.
- [ ] 4.2 Open a second throwaway PR touching `agents/` against the real project. Confirm via the same `check-runs` API call that the eval-gate step runs this time (visible in the `AgentTests` job's log and in the published `eval-report` artifact), and that no `JenkinsContractGate`/`BuildAndPushImages`/`UpdateGitOps` check-run appears for this PR either.
- [ ] 4.3 Close both throwaway PRs without merging once 4.1-4.2 are confirmed, same as `close-ci-eval-gate-gaps`'s own verification PRs.
- [ ] 4.4 Confirm against the next real push to `master` (or a deliberate trivial push) that all five stages still run, including the eval-gate step regardless of path, via the same `check-runs` API call against that push's commit SHA.

## 5. Reconcile with close-ci-eval-gate-gaps

- [ ] 5.1 In `openspec/changes/close-ci-eval-gate-gaps/tasks.md`, mark task group 3 (3.1-3.3) as superseded by this change rather than leaving it as a completed description of the current trigger mechanism (which this change replaces), so a future reader of that change's tasks isn't misled about how PR-scoping actually works after this change lands.
- [ ] 5.2 In `openspec/changes/close-ci-eval-gate-gaps/specs/ci-eval-gate/spec.md`, remove its `### Requirement: Eval gate runs only for agent-relevant triggers` block (the trigger-level `paths:` filter this change's `ci-eval-gate` delta's `Eval gate runs in the AgentTests job` requirement now supersedes), so that change's own delta doesn't land a conflicting description of the same behavior in the main spec when it archives. Verify by confirming the remaining delta still validates: `openspec validate close-ci-eval-gate-gaps --strict`.
- [ ] 5.3 Re-verify `close-ci-eval-gate-gaps` task 4.3 (the `eval-report` pipeline artifact) against this change's new trigger shape - it should still hold, since this change doesn't touch the artifact-publishing step, only what gates the step before it.

## Workflow follow-up

- Archive this change once 4.1-4.4's real-pipeline verifications and 5.1-5.3's reconciliation with `close-ci-eval-gate-gaps` have all been observed passing.
- Verify the archived result against `openspec/specs/ci-pr-validation/spec.md` and `openspec/specs/ci-eval-gate/spec.md`.
