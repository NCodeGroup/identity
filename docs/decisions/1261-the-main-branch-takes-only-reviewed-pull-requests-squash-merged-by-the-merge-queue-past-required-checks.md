# 1261. The main branch takes only reviewed pull requests, squash-merged by the merge queue past required checks

- **Status:** Accepted
- **Date:** 2026-11-01
- **Deciders:** NCode Group
- **Refines:** [project-template ADR-0005](project-template/0005-the-default-branch-accepts-changes-only-through-pull-requests.md), [project-template ADR-0006](project-template/0006-a-person-merges-every-pull-request.md), [project-template ADR-0022](project-template/0022-ncode-reviews-approval-gates-the-merge.md), [project-template ADR-0036](project-template/0036-a-required-approval-is-met-by-ncode-reviews-approver-app.md), [project-template ADR-0064](project-template/0064-the-merge-gate-keeps-defects-off-the-default-branch-and-is-held-to-that-all-the-time.md), [project-template ADR-0065](project-template/0065-under-merge-auto-an-agent-lands-a-clean-pull-request-through-auto-merge.md), [project-template ADR-0066](project-template/0066-under-merge-auto-an-agent-resolves-a-thread-once-its-remediation-is-confirmed.md)
- **Supersedes:** [project-template ADR-0013](project-template/0013-pull-requests-merge-with-a-merge-commit-or-by-rebasing.md)

## Context

A direct push is the one path by which an unchecked commit would reach the trunk. The family therefore protects `main`
so that every change reaches it through a pull request that has passed the gate, including a cloud agent's `copilot/*`
branch and a Dependabot pull request.

[project-template ADR-0013](project-template/0013-pull-requests-merge-with-a-merge-commit-or-by-rebasing.md) makes a
merge commit or a rebase the way a pull request merges, and asks a project that squash-merges to supersede it in one
record. A plan's title is a conventional commit subject, and its `Plan step N` commits are checkpoints that each pass
one step's check
([project-template ADR-0003](project-template/0003-agent-work-is-planned-on-a-frontier-model-and-executed-on-a-cheaper-one.md)).
The merge queue runs the full gate on the merged result
([ADR-1263](1263-branches-and-pull-requests-run-an-affected-gate-and-the-merge-queue-runs-the-full-gate.md)). The merge
gate
([project-template ADR-0064](project-template/0064-the-merge-gate-keeps-defects-off-the-default-branch-and-is-held-to-that-all-the-time.md))
checks everything a person's click on the merge button would, so a clean pull request lands through auto-merge
([project-template ADR-0065](project-template/0065-under-merge-auto-an-agent-lands-a-clean-pull-request-through-auto-merge.md)).

## Decision

`main` accepts changes only through pull requests. A pull request merges by squash through the merge queue, and an agent
opens it as a draft that lands through auto-merge once it is clean and the merge gate is complete.

1. **The ruleset.** The repository ruleset `main` targets the default branch, is active and has no bypass actors. Its
   rules are `deletion`, `non_fast_forward`, `required_linear_history`, `pull_request` (one required approval, of the
   last push, stale reviews dismissed on push, every review thread resolved), `required_status_checks` with the strict
   up-to-date policy, `merge_queue` and `code_scanning` (CodeQL). These are the parts of the merge gate that
   [project-template ADR-0064](project-template/0064-the-merge-gate-keeps-defects-off-the-default-branch-and-is-held-to-that-all-the-time.md)
   defines, and `.template/Test-MergeGate.ps1` finds each of them present.
2. **The merge queue.** It squash-merges, groups only all-green entries (`ALLGREEN`), builds and merges at most 5
   entries at a time and times out a check after 60 minutes. Its run on the merged result stands for a branch that is
   up to date with `main`.
3. **The required checks** are the jobs that build, test, lint and package the family, each reported by GitHub Actions:
   `build-and-test` (the gate job of `.NET CI`, whose Definition of Done step runs `./build/dod.ps1`, under the name the
   merge gate requires for a project's build job), `Markdown checks`, `Dependency review`,
   `Lint, typecheck, test, build`, `Lint and render the host chart`, `Container image` (project-template's, which
   builds, checks and scans every image), `Helm chart` (project-template's, which lints both charts and applies each to
   a kind cluster as a server-side dry run) and `End-to-end`. Codecov's statuses are not required, because a third
   party's outage would block every merge, and `copilot-setup-steps` is not required, because it reports only when its
   own workflow file changes.
4. **A required check reports on every pull request.** A path-filtered workflow would leave its check pending, so
   Frontend CI decides inside its `Detect frontend changes` job whether `Lint, typecheck, test, build` runs, and a
   skipped job reports success. A gating workflow added later joins the ruleset and reports on every pull request and
   on `merge_group`.
5. **Repository settings match the ruleset.** Merge commits are disabled; a squash commit takes the pull request's
   title (`PR_TITLE`) and description (`PR_BODY`); head branches are deleted on merge; auto-merge and "update branch"
   are enabled.
6. **The squash commit.** A pull request lands as one commit whose subject is the pull request title (a plan's
   conventional-commit title) and whose body is its description. A plan's `Plan step N` checkpoints stay on the pull
   request's branch, and `git log` on `main` reads one conventional commit per pull request. GitHub copies the
   co-author trailers of every branch commit into the squash commit, so a trailer a tool adds reaches `main`; nothing
   checks for it ([project-template ADR-0018](project-template/0018-agent-attribution-is-avoided-not-enforced.md)).
7. **Drafts and landing.** An agent opens every pull request as a draft, and a draft cannot enter the merge queue.
   `AGENTS.md`'s Landing section says `merge: auto`: once a pull request is clean (every required check passes on the
   last push, NCode Review's approval of the last push is in, no blocker or should-fix finding is open, and every
   discussion is remediated and replied to) and `.template/Test-MergeGate.ps1 -Landing` finds the merge gate complete,
   `/run-issues`, `/run-issues-all-in` and `/run-feedback` resolve only the threads
   [project-template ADR-0066](project-template/0066-under-merge-auto-an-agent-resolves-a-thread-once-its-remediation-is-confirmed.md)
   lets them, mark it ready and turn on auto-merge
   ([project-template ADR-0065](project-template/0065-under-merge-auto-an-agent-lands-a-clean-pull-request-through-auto-merge.md)).
   The merge queue squash-merges it, as decision 2 says. An agent never presses merge, changes a ruleset, dismisses a
   review, merges through a bypass or force-pushes. The author keeps every power: an unresolved review thread holds the
   pull request, and turning auto-merge off stops it. While the gate is incomplete, or for a pull request no landing
   command runs on, the author lands it by resolving every thread, clicking **Ready for review** and enabling auto-merge
   (`gh pr merge <number> --auto --squash`).
8. **Threads are checked on entry only.** GitHub checks thread resolution when a pull request enters the merge queue
   and not again before the queue merges it, so a pull request already in the queue is removed from it before it is
   reviewed again or changed.
9. **The required approval is NCode Review's.** The NCode Review Approver, an app that can write, submits it for a
   review that leaves no blocker or should-fix finding open, from the key the `code-review` environment holds, which
   only `main` can deploy to. A push dismisses it, so a `/review` comment after each push asks for the review again
   ([project-template ADR-0022](project-template/0022-ncode-reviews-approval-gates-the-merge.md),
   [project-template ADR-0036](project-template/0036-a-required-approval-is-met-by-ncode-reviews-approver-app.md)).

## Options considered

- **An unprotected trunk.** Rejected: a direct push skips the gate that CI already runs.
- **Classic branch protection.** Rejected: a ruleset is GitHub's current, visible and composable mechanism.
- **Merge commits.** Rejected: they break the linear history that `git bisect` and the changelog rely on.
- **Rebase merges.** Rejected: each unverified `Plan step` checkpoint, which only its own step's check verified, would
  land on `main`.
- **Requiring every status, including Codecov and `copilot-setup-steps`.** Rejected: see decision 3.
- **A person merges every pull request.** Rejected: the person's click checks nothing the merge gate doesn't, and every
  pull request waits for someone at the keyboard.
- **Opening a pull request ready with auto-merge on.** Rejected: auto-merge waits only for what the ruleset requires, so
  a pull request with an unanswered top-level comment would merge.
- **A label-triggered workflow that submits review states.** Rejected: unresolved threads and the draft state already
  carry the author's decision without extra automation.
- **Squash through the merge queue (chosen).** A linear `main` with one commit per pull request, each the merged result
  that the full gate passed, under a conventional commit subject.

## Consequences

- The push protocol pushes a topic branch and opens or updates its pull request; it never pushes `main`.
- A workflow added later whose job gates merges is added to the ruleset's required checks, and it must report on every
  pull request, as Frontend CI does.
- A merge to `main` waits for the required checks, and `git log` on `main` reads as one conventional commit per pull
  request; the step commits remain on the merged pull request.
- A trailer that a tool adds to a branch commit can reach `main` through the squash commit.
- A pull request whose last push NCode Review hasn't approved can't enter the merge queue: a push after its approval
  needs a `/review` comment, and a review that leaves a blocker or should-fix finding open approves nothing.
- A clean pull request lands with no person's action, so the merge gate carries the whole review. The `Merge gate`
  workflow (`.github/workflows/merge-gate.yml`) keeps an issue labelled `merge-gate` open while a part of the gate is
  missing, and nothing lands through auto-merge until it is complete.

## References

- [ADR-1263](1263-branches-and-pull-requests-run-an-affected-gate-and-the-merge-queue-runs-the-full-gate.md) — the merge queue runs
  the full gate.
- [ADR-1170](1170-agent-work-is-planned-on-claude-opus-and-executed-step-by-step-on-claude-sonnet.md) — the
  plan-and-execute workflow whose push protocol opens the pull request.
- [ADR-1025](1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md) — the
  greenfield pre-release posture.
- [project-template ADR-0005](project-template/0005-the-default-branch-accepts-changes-only-through-pull-requests.md),
  [project-template ADR-0006](project-template/0006-a-person-merges-every-pull-request.md),
  [project-template ADR-0013](project-template/0013-pull-requests-merge-with-a-merge-commit-or-by-rebasing.md),
  [project-template ADR-0018](project-template/0018-agent-attribution-is-avoided-not-enforced.md),
  [project-template ADR-0022](project-template/0022-ncode-reviews-approval-gates-the-merge.md),
  [project-template ADR-0036](project-template/0036-a-required-approval-is-met-by-ncode-reviews-approver-app.md),
  [project-template ADR-0064](project-template/0064-the-merge-gate-keeps-defects-off-the-default-branch-and-is-held-to-that-all-the-time.md),
  [project-template ADR-0065](project-template/0065-under-merge-auto-an-agent-lands-a-clean-pull-request-through-auto-merge.md)
  and
  [project-template ADR-0066](project-template/0066-under-merge-auto-an-agent-resolves-a-thread-once-its-remediation-is-confirmed.md).
- [project-template ADR-0001](project-template/0001-conventions-and-lessons-live-in-the-repository.md) — why the
  workflow is recorded in the repository.
- [`GOVERNANCE.md`](../../GOVERNANCE.md) — change control and the required checks.
- [`CONTRIBUTING.md`](../../CONTRIBUTING.md) — the day-to-day contributor workflow.
- [NCodeGroup/project-template#200](https://github.com/NCodeGroup/project-template/issues/200).
