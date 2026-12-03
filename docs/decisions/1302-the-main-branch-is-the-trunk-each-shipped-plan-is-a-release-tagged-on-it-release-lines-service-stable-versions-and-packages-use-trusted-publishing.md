# 1302. The main branch is the trunk, each shipped plan is a release tagged on it, release lines service stable versions, and packages use trusted publishing

- **Status:** Accepted
- **Date:** 2026-12-02
- **Deciders:** NCode Group
- **Refines:** [project-template ADR-0004](project-template/0004-trunk-based-development-on-the-default-branch.md),
  [project-template ADR-0016](project-template/0016-releases-are-tagged-and-published-when-their-pull-request-merges.md)

## Context

[project-template ADR-0004](project-template/0004-trunk-based-development-on-the-default-branch.md) makes the default
branch the one trunk and leaves release lines to a decision of each project. The family publishes NuGet packages in
lockstep ([ADR-1003](1003-the-family-versions-in-lockstep-from-one-version-json-and-ships-source-linked-symbol-packages.md));
a consumer pins a `major.minor` and expects patches for it while `main` moves on.

Nerdbank.GitVersioning stamps a clean version, with no commit-height suffix, only on the refs that
`publicReleaseRefSpec` in [`version.json`](../../version.json) matches: `main`, the `release/vX.Y` lines and `v*` tags.
project-template tags and publishes a release as its plan's pull request merges
([project-template ADR-0016](project-template/0016-releases-are-tagged-and-published-when-their-pull-request-merges.md)),
and publishes a release's container images from that release alone
([project-template ADR-0071](project-template/0071-a-release-publishes-its-container-image-to-the-github-container-registry.md)).
The hosted platform deploys released artifacts, and a branch records no approval for a deployment.

Two other forces shape the rule. The merge queue already tests every contributor's branch on the merged result, and
release lines already keep shipped versions apart from work in progress. And the one write-scoped permission CI needs,
for the coverage upload, stays out of the job that runs third-party build and test code
([ADR-1143](1143-ci-presents-test-results-and-hand-written-code-coverage-through-job-summaries-annotations-and-codecov.md)).

nuget.org versions are permanent, so a version a package consumer never needed stays listed for good.

## Decision

**`main` is the one trunk, every plan that ships is a release tagged on it, release lines service stable versions from
the first stable release, and a maintainer publishes a release's packages through a short-lived nuget.org key.**

### The trunk

1. **`main` is the one trunk at any team size or release state.** There is no long-lived integration branch. Work lands
   through short-lived branches that target `main` and are deleted on merge.
2. **Tooling keys off the trunk.** The host's status and scanning attach to the default branch, and
   `publicReleaseRefSpec` in `version.json` matches `main`, `release/vX.Y` and `v*` tags, so those builds carry a clean
   version.

### Releases

3. **Every plan that ships is a release tagged on `main`.** `AGENTS.md`'s Landing section says `release: tag+release`. A
   plan that changes what a release ships carries a `Release:` line
   ([project-template ADR-0032](project-template/0032-a-plan-is-released-only-when-it-changes-what-a-release-ships.md)),
   and its last step sets `version.json`'s version and both charts' `version` and `appVersion` to it. When its pull
   request merges, the `Tag and publish release` workflow tags the merge commit `v<version>`, signed with gitsign, and
   publishes the GitHub release with the catalog, the changelog's `## [Unreleased]` and the entry files in
   `changelog.d/`, as its notes
   ([project-template ADR-0081](project-template/0081-changelog-entries-are-a-file-per-plan-and-the-merge-settles-the-version.md)).
   The merge is the decision to release
   ([project-template ADR-0063](project-template/0063-the-default-branch-is-always-deployable-and-the-merge-gate-is-the-only-gate.md)).
4. **Until the first stable release every release is `v0.x.y`.** A plan raises the minor version, or the patch version
   for a fix, docs, tests or refactor plan. A release carries no prerelease label: `Publish-Release.ps1` tags `vX.Y.Z`
   only, and a major version of 0 marks the pre-release
   ([NCodeGroup/project-template#721](https://github.com/NCodeGroup/project-template/issues/721)). The first stable
   release is `v1.0.0`.
5. **Each release publishes its images, charts and OpenAPI document** at its version
   ([ADR-1505](1505-every-release-publishes-the-host-console-and-directory-images-the-charts-and-the-openapi-document-at-its-version.md)).

### Release lines

6. **From the first stable release, each shipped `major.minor` is serviced from `release/vX.Y`** (`version.json`
   `release.branchName`), cut from its `vX.Y.0` tag. A patch release is an annotated tag `vX.Y.Z` on its line, never
   moved or deleted; its images publish once project-template publishes from a release line
   ([NCodeGroup/project-template#716](https://github.com/NCodeGroup/project-template/issues/716)), which the first
   release line needs.
7. **Two rulesets protect the lines and tags.**
   - The `release-lines` ruleset (`refs/heads/release/v*`, no bypass actors) requires a pull request with every thread
     resolved, the same required checks as `main` with the branch up to date (strict), linear history, no force push and
     no deletion. It has no merge queue, which does not apply to a wildcard branch pattern.
   - The `release-tags` ruleset (`refs/tags/v*`) lets a tag be created but never deleted, updated or force-moved.
8. **Servicing is upstream-first.** A fix merges to `main`, then a backport pull request cherry-picks it with
   `git cherry-pick -x` onto `backport/<pr>-vX.Y`, cut from `release/vX.Y`. A `backport vX.Y` label makes the `Backport`
   workflow (`build/backport.ps1`) do it; the workflow comments when the cherry-pick conflicts or the line does not
   exist. A fix that cannot apply to `main` lands on the line by a pull request that states why. A patch release is a
   `vX.Y.Z` tag on the line, and a hotfix follows the same flow, expedited.
9. **Deployment is gated by an environment, not a branch.** Promotion to a hosted environment goes through a GitHub
   deployment environment with its own required reviewers and secrets, so the approval is recorded against the
   deployment.

### Package publishing

10. **A maintainer chooses the releases whose packages publish.** `.github/workflows/publish-packages.yml` runs from the
    Actions tab on a release's tag, with the tag as its `tag` input, never on its own: every shipped plan is a release,
    and nuget.org versions are permanent.
11. **Only a release tag on a protected line publishes.** It refuses a run whose ref isn't its tag input and a tag whose
    commit neither `main` nor a release line holds (`build/release-tag.ps1`).
12. **One version, the one the tag names.** After the full Definition of Done packs every shippable project,
    `build/package-version.ps1` requires the packages to share one version, the tag's without its `v`. Until the first
    stable release the packages publish unsigned; signed and timestamped publishing is issue
    [#184](https://github.com/NCodeGroup/identity/issues/184).
13. **Two jobs.**
    - `build` runs the gate and uploads the packages with read-only permissions.
    - `publish` runs in the protected `nuget` environment (required reviewers, a deployment rule for `v*` tags) with
      `contents: read` and `id-token: write`. It exchanges its OIDC token for a job-lived API key through nuget.org
      trusted publishing (`NuGet/login`, organization Actions variable `NUGET_USER`), under a policy for this
      repository, workflow and environment. No long-lived API key exists.
14. **A version publishes once.** The publish job refuses a version every package of which is already on nuget.org, so a
    run for a published release fails instead of reporting success for nothing. It pushes with `--skip-duplicate`, so a
    run that failed part way completes when run again, and pushes each package's `.snupkg` to the symbol server.

## Options considered

- **An integration branch.** Rejected: it adds a merge step and splits history for isolation that nothing lacks, because
  release lines keep shipped versions apart and the merge queue tests every branch on the merged result.
- **Release lines from the first release.** Rejected: before the first stable release nothing is serviced, and every
  consumer takes the newest release (SECURITY.md).
- **Releases tagged only on release lines, with `release: none`.** Rejected: project-template publishes a release's
  images only from a release tagged on the default branch
  ([project-template ADR-0071](project-template/0071-a-release-publishes-its-container-image-to-the-github-container-registry.md)),
  and a per-merge version gives no release notes, signed tag or record of what was published.
- **Publishing every release's packages on its own.** Rejected: every shipped plan is a release, and nuget.org versions
  are permanent, so a version per plan buries the ones a package consumer needs.
- **A prerelease label on each release, such as `v0.2.0-alpha`.** Rejected: `Publish-Release.ps1` tags `vX.Y.Z` only,
  and a major version of 0 already marks the pre-release.
- **A long-lived API key in a secret.** Rejected: trusted publishing issues a key that lives for the job, scoped to this
  workflow.
- **One trunk, a release per shipped plan, release lines from the first stable release, and packages published by a
  maintainer through trusted publishing (chosen).**

## Consequences

- `main` is always the newest verified state, and its newest tag is the newest release; a release line takes only the
  fixes backported to it.
- Each fix a release line needs costs one backport pull request.
- A release's notes are the catalog as it stands when the release merges: the changelog's `## [Unreleased]` and the
  entry files in `changelog.d/`.
- Release publishing ([#184](https://github.com/NCodeGroup/identity/issues/184)) reuses the trusted publishing policy,
  the `nuget` environment and the two-job shape, adding signing, timestamping and `dotnet nuget verify`.
- The `nuget` environment, the trusted publishing policy for `NCodeGroup/identity` and `publish-packages.yml`, and the
  `NUGET_USER` variable are configured on the host, not in the repository. `NUGET_USER` is an `NCodeGroup` organization
  variable, so every repository that publishes to the same nuget.org account reads one value; a repository or
  environment variable of the same name would override it, so none is defined.

## References

- [project-template ADR-0004](project-template/0004-trunk-based-development-on-the-default-branch.md) — the trunk this
  record refines.
- [project-template ADR-0001](project-template/0001-conventions-and-lessons-live-in-the-repository.md) — why this stance
  is recorded in the repository.
- [project-template ADR-0016](project-template/0016-releases-are-tagged-and-published-when-their-pull-request-merges.md)
  — the release a plan's merge tags and publishes.
- [project-template ADR-0032](project-template/0032-a-plan-is-released-only-when-it-changes-what-a-release-ships.md) —
  the plans that release.
- [project-template ADR-0063](project-template/0063-the-default-branch-is-always-deployable-and-the-merge-gate-is-the-only-gate.md)
  — the merge as the decision to release.
- [project-template ADR-0071](project-template/0071-a-release-publishes-its-container-image-to-the-github-container-registry.md)
  — the images a release publishes.
- [ADR-1505](1505-every-release-publishes-the-host-console-and-directory-images-the-charts-and-the-openapi-document-at-its-version.md)
  — what a release publishes.
- [ADR-1025](1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md) — the
  greenfield pre-release posture this decision shares.
- [ADR-1261](1261-the-main-branch-takes-only-reviewed-pull-requests-squash-merged-by-the-merge-queue-past-required-checks.md)
  — the pull request rule on `main`.
- [ADR-1263](1263-branches-and-pull-requests-run-an-affected-gate-and-the-merge-queue-runs-the-full-gate.md) — the gates
  of branches and release lines.
- [ADR-1143](1143-ci-presents-test-results-and-hand-written-code-coverage-through-job-summaries-annotations-and-codecov.md)
  — no write-scoped permission in the job that runs third-party code.
- [`GOVERNANCE.md`](../../GOVERNANCE.md#releases-branches--tags), [`CONTRIBUTING.md`](../../CONTRIBUTING.md) and
  [`version.json`](../../version.json).
- [nuget.org trusted publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing) and
  [GitHub Actions OIDC](https://docs.github.com/actions/security-for-github-actions/security-hardening-your-deployments/about-security-hardening-with-openid-connect).
- Issues [#324](https://github.com/NCodeGroup/identity/issues/324),
  [#184](https://github.com/NCodeGroup/identity/issues/184) and
  [#439](https://github.com/NCodeGroup/identity/issues/439).
