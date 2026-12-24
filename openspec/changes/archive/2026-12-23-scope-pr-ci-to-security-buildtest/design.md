# Design

## Context

See `proposal.md` for motivation. Relevant current state, verified directly against the repo and a real Azure DevOps run:

- `pipelines/azure-pipelines.yml` currently has `pr: branches: include: [master]` with `paths: include: [agents/*, pipelines/azure-pipelines.yml]` - added by `close-ci-eval-gate-gaps` (task 3.1). Confirmed live via two throwaway verification PRs (`test/pr-scoping-unrelated`, `test/pr-scoping-agents`, both closed): a PR touching only an unrelated path produced zero GitHub check-runs (no build queued at all); a PR touching `agents/` produced six check-runs, one per job - `AbdulmueezEmiola.PETRA (Security scans Gitleaks)`, `(Security scans Semgrep)`, `(Build and test DotNet)`, `(Build and test AgentTests)` all `success`, plus the overall `AbdulmueezEmiola.PETRA` and `(Jenkins XML contract tests (required gate) WaitForJenkins)` both `cancelled` - the run was still polling when the PR was closed.
- Azure Pipelines' GitHub integration posts one check-run per job (not one combined status for the whole pipeline), named `<org>.<project> (<stage> <job>)`. This matters for later branch-protection work: a required check names a specific job, not "the pipeline" as a whole.
- `JenkinsContractGate`'s `WaitForJenkins` job (`dependsOn: BuildAndTest`) has no `condition:` today - it runs for any triggered build. `pipelines/Jenkinsfile` is configured as a plain (non-multibranch) Pipeline job pointed at the repo with `pollSCM('H/2 * * * *')` and no PR-ref fetch configured, so it only ever builds `master` - confirmed directly by the user, consistent with the setup instructions in `pipelines/README.md` ("New Item → Pipeline... script path `pipelines/Jenkinsfile`", no mention of a multibranch job or PR-ref refspec). A PR build's commit SHA (the merge-ref commit, not a `master` commit) will never get a `jenkins/xml-contract-tests` status from Jenkins, so `wait-for-jenkins-status.sh` polls until its 900s timeout fails the job, unless the PR closes first and the run is cancelled - exactly what the verification PR showed.
- `BuildAndPushImages` already has `condition: and(succeeded(), eq(variables['Build.SourceBranch'], 'refs/heads/master'))`. For a PR build, `Build.SourceBranch` is the merge-ref (`refs/pull/<id>/merge`), not `refs/heads/master`, so this condition already correctly evaluates false on a PR - this pattern is reused for `JenkinsContractGate` below rather than inventing a different check (e.g. `Build.Reason`).
- `UpdateGitOps` (`dependsOn: BuildAndPushImages`) has no explicit condition of its own; Azure Pipelines' default stage condition is `succeeded()` on all direct dependencies, and a dependency whose own `condition:` evaluated false is reported `Skipped`, not `Succeeded` - so `UpdateGitOps` already cascades to skipped whenever `BuildAndPushImages` is skipped, with no change needed here. The same cascade means giving `JenkinsContractGate` a master-only condition is sufficient on its own to also skip `BuildAndPushImages` and `UpdateGitOps` on a PR build, independent of `BuildAndPushImages`'s own branch condition - the two mechanisms are redundant on purpose, matching the belt-and-suspenders style already present in this file.
- Azure Pipelines has no built-in condition predicate for "which paths did this run change" - `close-ci-eval-gate-gaps`'s design.md noted this when choosing the trigger-level `paths:` filter instead. Moving the check to the step level (this change's whole point) means that reasoning no longer applies; a script step computing the diff itself is now necessary, not a rejected alternative.
- For a PR build, `System.PullRequest.TargetBranch` is a predefined variable holding the PR's target ref (e.g. `refs/heads/master`); for a non-PR (push) build it is unset. `Build.Reason` is `PullRequest` for a PR-validation build and `IndividualCI` (or similar) for a push - either variable can distinguish "is this a PR build" at the step level.

## Goals / Non-Goals

**Goals:**
- Give every pull request real `dotnet test` + security-scanner coverage before merge, not just PRs that happen to touch `agents/**`.
- Stop `JenkinsContractGate` from hanging/failing on a PR build, by construction, not by reducing how many PRs reach it.
- Keep the Gemini eval-gate's cost control (only run it when the agent or pipeline file changed) intact, moved to a mechanism that doesn't also gate the rest of the pipeline.

**Non-Goals:**
- GitHub branch protection / required status checks - a separate, not-yet-decided piece of work; this change only makes the underlying pipeline runs correct and informative. (Noted in the conversation that led to this change: Azure Pipelines posts one check-run per job, which is what a future required-check setup would need to name.)
- Changing what `IntegrationTests` does or doesn't run in CI - out of scope, untouched by this change.
- Reconsidering `BuildAndPushImages`/`UpdateGitOps`'s existing master-only condition - already correct; this change only adds the missing equivalent to `JenkinsContractGate`.

## Decisions

**Drop the `pr: paths:` filter entirely, rather than widening it.**
Alternative considered: keep a `paths:` filter but broaden it to match everything (effectively a no-op) - rejected as needless indirection; omitting `paths:` under `pr:` is the documented way to trigger on every path, and is what the pipeline did before `close-ci-eval-gate-gaps` added the filter (confirmed in that change's own design.md).

**Give `JenkinsContractGate` its own `condition:`, rather than relying only on `BuildAndPushImages`'s existing one.**
`BuildAndPushImages`'s condition already prevents it and `UpdateGitOps` from running on a PR, but `JenkinsContractGate` itself would still run and hang/fail without its own condition - its dependents being skipped doesn't stop it from running first. The fix has to be on `JenkinsContractGate` directly.

**Detect "did this PR touch `agents/**`" with a script step inside the `AgentTests` job, gating only the eval-gate step's `condition:` - not a job-level or stage-level condition.**
The `AgentTests` job's pytest steps (agent + compliance-reviewer smoke tests) should run on every PR regardless of path, same as `DotNet`'s tests - only the Gemini-calling step itself needs the path gate. A step-level `condition:` referencing an earlier step's output variable (`##vso[task.setvariable variable=agentsChanged;isOutput=true]`) is the standard Azure Pipelines pattern for this; the detection step itself runs unconditionally (cheap - a `git diff --name-only`) and is a no-op (empty-string output treated as "changed") for a push build, where the gate must run regardless of path per the unchanged push-to-master requirement.

**Diff against `System.PullRequest.TargetBranch` for a PR build; skip the diff and default to "run the gate" for a push build.**
A push to `master` must always run the gate regardless of path (unchanged from today, confirmed in this change's conversation and in `ci-eval-gate`'s existing requirement) - the detection step only needs to compute anything when `Build.Reason` is `PullRequest`; otherwise it can set the output straight to `true` without running `git diff` at all.

## Risks / Trade-offs

- **Every PR now spends Microsoft-hosted Azure Pipelines minutes on `Security` + `BuildAndTest`, not just agent-touching ones** → Accepted; this is the intended effect (real coverage per PR), and stays within the free 1,800 min/month tier at this project's current PR volume (CLAUDE.md §6).
- **The changed-paths detection step is new, hand-written logic (`git diff --name-only`) rather than a platform-provided filter** → Mitigated by keeping it small and single-purpose (list paths, grep for the two patterns, set one output variable); it only has to agree with the pattern the dropped `pr: paths:` filter already used (`agents/*`, `pipelines/azure-pipelines.yml`), not invent new scoping rules.
- **This change's `ci-eval-gate` delta and `close-ci-eval-gate-gaps`'s own unarchived `ci-eval-gate` delta ("Eval gate runs only for agent-relevant triggers") both touch the same requirement area with different mechanisms** → Tracked explicitly as a task (see `tasks.md`): `close-ci-eval-gate-gaps`'s task 3 and its spec delta must be reconciled (the trigger-level filter dropped from its delta) before either change archives, so the main `ci-eval-gate` spec doesn't receive two conflicting descriptions of how the gate is scoped.
- **`JenkinsContractGate`'s fix is confirmed correct by reasoning about `Build.SourceBranch` and the existing `BuildAndPushImages` precedent, not yet by a second live PR run** → Accepted for the design stage; `tasks.md` includes a real-PR verification step, same rigor `close-ci-eval-gate-gaps` applied to its own trigger changes.

## Migration Plan

1. Edit `pipelines/azure-pipelines.yml`: drop `pr: paths:`, add `JenkinsContractGate`'s condition, add the `AgentTests` job's changed-paths-detection step and the eval-gate step's new `condition:`. Validate with the existing `python3 -c "import yaml; yaml.safe_load(...)"` check.
2. Open a throwaway PR touching only an unrelated path (mirroring `close-ci-eval-gate-gaps`'s own verification PRs) and confirm: `Security` and `BuildAndTest` run and succeed, the eval-gate step is skipped (visible in the `AgentTests` job's step log), and no `JenkinsContractGate`/`BuildAndPushImages`/`UpdateGitOps` check-run appears at all.
3. Open a second throwaway PR touching `agents/` and confirm the eval-gate step runs this time, and still no Jenkins/image/GitOps check-runs appear.
4. Push a trivial commit to `master` (or confirm against the next real push) and confirm all five stages still run, including the eval-gate step regardless of path.
5. Update `pipelines/README.md` to describe the new shape.
6. Reconcile `close-ci-eval-gate-gaps`: drop or rewrite its task 3 (3.1-3.3) and its `ci-eval-gate` spec delta's "Eval gate runs only for agent-relevant triggers" requirement, since this change supersedes the mechanism (trigger-level path filter) it implemented; re-verify that change's task 4.3 (eval-report artifact) against this change's new trigger shape before either change archives.
7. Rollback: each edit to `pipelines/azure-pipelines.yml` is independently revertable (restore the `paths:` filter, remove the new condition/step) with no live-resource or data-migration concern - this is pipeline-definition and documentation only.
