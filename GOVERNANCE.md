# Governance — NCode.Identity

NCode.Identity is an open-source authentication/identity library family for .NET. This document records how the
repository is owned, changed, versioned, and released. Governance is enforced in portable repository primitives (a
scripted Definition of Done, tag-driven releases, and — once shipped — protected branches) so it does not depend on
any one host feature.

## Roles

The NCode Group owns NCode.Identity. This table says who does what.

| Role | Who | Responsibilities |
| --- | --- | --- |
| Maintainer | @polewskm | Sets direction, triages issues, reviews and merges pull requests, cuts releases, answers vulnerability reports, owns the repository's settings |
| Contributor | Anyone | Opens issues, and a pull request a maintainer asked for on its issue, under [CONTRIBUTING.md](CONTRIBUTING.md) and the [Code of Conduct](CODE_OF_CONDUCT.md) |
| Automation | `ncode-review[bot]`, `ncode-review-approver[bot]`, Dependabot, GitHub Actions | Reviews every pull request and approves one whose review leaves no blocker or should-fix finding open, as `ncode-review-approver[bot]`, whose approval meets the ruleset's one required approval ([ADR-1261](docs/decisions/1261-the-main-branch-takes-only-reviewed-pull-requests-squash-merged-by-the-merge-queue-past-required-checks.md), [project-template ADR-0036](docs/decisions/project-template/0036-a-required-approval-is-met-by-ncode-reviews-approver-app.md)); proposes dependency updates; runs CI and publishes the images, the charts and the OpenAPI document of each release; never merges a pull request, except the NCode Review pin bump that `code-review-auto-merge.yml` merges once its checks pass and it is approved |

Only a maintainer has write access, and everyone with write access submits only work they have the right to submit under
`Apache-2.0`. A contributor who keeps contributing reviewed, merged work can be invited to become a maintainer; the
maintainers decide, and this file records the change. Path-scoped required reviewers (a `CODEOWNERS` file) wait until
there is more than one maintainer.

## Continuity

The repository, its issues, decision records, build, release automation and documentation all live in the `NCodeGroup`
GitHub organization, so anyone given access to it can carry the project on with no knowledge held elsewhere. A release's
packages reach nuget.org through trusted publishing, which keeps no stored API key to hand over, and its images, charts
and OpenAPI document reach GHCR through the repository's own and project-template's workflows. The organization's owners
can administer every repository it holds, so they can step in when the repository's maintainers can't.

Owners today: @polewskm, the organization's one owner.

Access continuity, the OpenSSF Best Practices criterion `access_continuity`, needs at least two people who can
administer the GitHub organization and the nuget.org packages under the `NCode` prefix; the same second owner gives the
bus factor of 2 that `bus_factor` asks for. The NCode Group has one maintainer, so continuity is incomplete, and the
silver level can't be claimed until a second owner exists
([docs/best-practices-badge.md](docs/best-practices-badge.md)).

## Scope

- **In scope:** the OpenID Connect / OAuth 2.0 protocol model and server building blocks — JOSE/JWT, cryptographic
  secrets, the OpenID message/environment model, grant handling and endpoints, persistence abstractions, and DI
  composition.
- **Out of scope:** application-specific policy and business rules. Consumers build those on top of the library.

## Repositories and naming

The product spans the repositories below.

| Repository                     | Visibility | Holds |
| ------------------------------ | ---------- | ----- |
| `NCodeGroup/Identity`          | Public     | The product: the NuGet packages (`src/`), the deployables (`hosts/`), the host, console and directory images, the host chart (`charts/ncode-identity-host`), the web apps' pnpm workspace (`frontend/`), and the decisions and issues of the product and its platform ([ADR-1502](docs/decisions/1502-code-a-self-hoster-could-use-is-public-and-identity-holds-the-products-and-platforms-decisions.md)) |
| `NCodeGroup/identity-platform` | Public     | The reusable OpenTofu modules, Kustomize components and stacks, and the platform's live configuration for `lab` and `production` ([ADR-1132](docs/decisions/1132-platform-infrastructure-code-is-public-on-github-and-its-state-and-backups-live-in-aws.md), [ADR-1133](docs/decisions/1133-the-hosted-platform-runs-only-the-published-artifacts-it-offers-self-hosters.md)) |
| `NCodeGroup/identity-cloud`    | Private    | Only the managed offering's proprietary parts: billing and metering, sign-up, the customer portal, support tooling and private runbooks |

- **Public or private.** Code is public when a self-hoster could use it. Anything in `identity-cloud` that a self-hoster
  would want belongs in `Identity` or `identity-platform`.
- **Decisions and issues.** The decisions and issues of `identity-platform` live in `Identity`. `identity-cloud` keeps
  its private decisions and issues itself; a decision about a public contract it relies on is recorded in `Identity`'s
  [`docs/decisions/`](docs/decisions/).
- **Naming.**
  - Repositories: a repository of .NET code is named for its root namespace, in the namespace's casing and without the
    leading `NCode.`, and every other repository in lowercase kebab case, product first: `Identity` for
    `NCode.Identity`, then `identity-platform` and `identity-cloud`
    ([NCodeGroup/.github ADR-1001](https://github.com/NCodeGroup/.github/blob/main/docs/decisions/1001-a-dotnet-repository-is-named-for-its-root-namespace-and-every-other-repository-in-lowercase.md)).
  - NuGet packages: `NCode.Identity.*`
    ([ADR-1500](docs/decisions/1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)), under the
    `NCode` ID prefix the NCode Group holds on nuget.org.
  - The chart and the images: `ncode-identity-*`: the chart `ncode-identity-host`, the images
    `ghcr.io/ncodegroup/ncode-identity-host`, `ghcr.io/ncodegroup/ncode-identity-management-console` and
    `ghcr.io/ncodegroup/ncode-identity-directory`.
  - npm workspace packages: under the `@ncodegroup` scope the NCode Group holds, product first, every one
    `"private": true` and none published: the workspace root `@ncodegroup/identity-frontend`, the packages
    `@ncodegroup/identity-<package>` such as `@ncodegroup/identity-ui` and `@ncodegroup/identity-api`, and the apps
    `@ncodegroup/identity-app-<app>`.
  - Domains: `ncodeid.*`
    ([ADR-1495](docs/decisions/1495-the-hosted-platform-runs-customer-environments-as-tenants-on-production-under-the-ncodeid-net-platform-domain.md)):
    `ncodeid.net` is the platform domain that carries every issuer, `ncodeid.com` the brand domain; the redirect-only
    `ncodeidentity.com` and `ncodeidentity.net` guard the name.
- **GitHub names.** Each repository's name on GitHub is the one the naming bullet gives, and every link and reference
  spells it that way, such as `https://github.com/NCodeGroup/Identity`. GitHub resolves a repository name without regard
  to case, so a link in any capitalization reaches the repository.

See [ADR-1502](docs/decisions/1502-code-a-self-hoster-could-use-is-public-and-identity-holds-the-products-and-platforms-decisions.md).

## Change control

- A change starts as a **GitHub issue**. A change that affects the **public outcome** (semantics, high-level logic,
  features, the public API/surface, or the validation/security posture — anything a consumer could observe) should
  reach agreement on the issue and be recorded as an **ADR** under [`docs/decisions/`](docs/decisions/) before the pull request.
  Bug fixes, patches, and small changes go straight to a PR that references the issue.
- `main` is the single trunk and accepts changes only through a pull request. A repository ruleset requires the pull
  request, the `build-and-test`, `Markdown checks`, `Dependency review`, `Lint, typecheck, test, build`,
  `Lint and render the host chart`, `Container image`, `Helm chart` and `End-to-end` status checks, resolved review
  threads, and linear history; it forbids force pushes and deletion, and nobody bypasses it. A pull request runs the
  fast gate: its `build-and-test` check runs only the tests its change reaches. A merge goes through the **merge
  queue**, which runs the full gate on the merged result and squash-merges one pull request at a time, so a branch need
  not be up to date with `main`. It requires one approval, of the last push, which the NCode Review Approver submits for
  a review that leaves no blocker or should-fix finding open; a push dismisses it. `AGENTS.md`'s Landing section says
  `merge: auto`, so `/run-issues`, `/run-issues-all-in` and `/run-feedback` land a clean pull request through auto-merge
  once `.template/Test-MergeGate.ps1 -Landing` finds this merge gate complete, and the `Merge gate` workflow keeps an
  issue labelled `merge-gate` open while a part of it is missing
  ([ADR-1261](docs/decisions/1261-the-main-branch-takes-only-reviewed-pull-requests-squash-merged-by-the-merge-queue-past-required-checks.md),
  [project-template ADR-0036](docs/decisions/project-template/0036-a-required-approval-is-met-by-ncode-reviews-approver-app.md),
  [project-template ADR-0064](docs/decisions/project-template/0064-the-merge-gate-keeps-defects-off-the-default-branch-and-is-held-to-that-all-the-time.md),
  [project-template ADR-0065](docs/decisions/project-template/0065-under-merge-auto-an-agent-lands-a-clean-pull-request-through-auto-merge.md);
  [ADR-1263](docs/decisions/1263-branches-and-pull-requests-run-an-affected-gate-and-the-merge-queue-runs-the-full-gate.md)
  for the gate tiers and the merge queue).
- The [scripted Definition of Done](build/dod.ps1) must pass — it is the single entrypoint that CI and developers run,
  each place in the gate tier that ADR-1263 assigns it. See [CONTRIBUTING](CONTRIBUTING.md).
- Versioning is **lockstep** across the whole family via Nerdbank.GitVersioning (one root `version.json`,
  [ADR-1003](docs/decisions/1003-the-family-versions-in-lockstep-from-one-version-json-and-ships-source-linked-symbol-packages.md)). From the first stable release,
  validation-affecting or otherwise breaking changes are **major** version bumps, and the public surface evolves
  backward-compatibly per [`docs/api-compatibility.md`](docs/api-compatibility.md)
  ([ADR-1025](docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)); before it, a breaking change
  needs no major version, deprecation step or migration path
  ([project-template ADR-0015](docs/decisions/project-template/0015-a-pre-release-project-describes-the-product-as-it-is.md)).

## Releases, branches & tags

- **Trunk.** `main` is the single trunk; there is no long-lived integration branch
  ([project-template ADR-0004](docs/decisions/project-template/0004-trunk-based-development-on-the-default-branch.md)).
  Until the first stable release every release is a `0.x.y` version.
- **Releases.** Every plan that ships is a release. Its `Release:` line names the version, and its changelog step sets
  that version in `version.json` and in both charts' `version` and `appVersion`. As its pull request merges, the
  template's `Tag and publish release` workflow (`.github/workflows/tag-release.yml`) tags the merge commit, signed with
  gitsign, and publishes the GitHub release with the catalog, the changelog's `## [Unreleased]` and the entry files in
  `changelog.d/`, as its notes, because the [Landing](AGENTS.md#landing) section of `AGENTS.md` says
  `release: tag+release`; the merge is the decision to release. A plan that changes nothing a release ships, such as one
  that changes only docs, CI or tests, is no release
  ([ADR-1302](docs/decisions/1302-the-main-branch-is-the-trunk-each-shipped-plan-is-a-release-tagged-on-it-release-lines-service-stable-versions-and-packages-use-trusted-publishing.md)).
- **Release lines.** From the first stable release, each shipped `major.minor` is serviced from a long-lived
  `release/vX.Y` branch, cut from its `vX.Y.0` tag. These branches match `publicReleaseRefSpec`, so their builds carry a
  clean version with no commit-height suffix. The ruleset `release-lines` (`release/v*`) protects them like `main`, but
  without a merge queue: every pull request runs the full gate on a branch up to date with its line
  ([ADR-1302](docs/decisions/1302-the-main-branch-is-the-trunk-each-shipped-plan-is-a-release-tagged-on-it-release-lines-service-stable-versions-and-packages-use-trusted-publishing.md);
  [ADR-1263](docs/decisions/1263-branches-and-pull-requests-run-an-affected-gate-and-the-merge-queue-runs-the-full-gate.md) for the gate).
- **Tags.** A release is an annotated tag `vMAJOR.MINOR.PATCH`, signed with gitsign: on `main` for each shipped plan,
  and on a release line for a patch of a stable `major.minor`. A tag is immutable — one tag = one published set of
  packages, images, charts and OpenAPI document; the ruleset `release-tags` forbids deleting or moving a `v*` tag. A
  patch tag on a release line publishes its images once the project template publishes from a release line
  ([NCodeGroup/project-template#716](https://github.com/NCodeGroup/project-template/issues/716)), which the first
  release line needs.
- **Servicing** is upstream-first. A fix merges to `main` first; a backport pull request cherry-picks it
  (`git cherry-pick -x`) onto a branch `backport/<pr>-vX.Y` cut from `release/vX.Y` and targets that line. Label the
  fix's pull request `backport vX.Y`, before or after it merges, and the `Backport` workflow
  (`.github/workflows/backport.yml`, `build/backport.ps1`) opens that pull request, or comments with the commands that
  finish it by hand when the cherry-pick conflicts; whoever cuts a release line creates its label
  (`gh label create "backport vX.Y"`). The workflow opens its pull requests as the GitHub App that the variable
  `BACKPORT_APP_CLIENT_ID` and the secret `BACKPORT_APP_PRIVATE_KEY` name (contents and pull requests: read and write),
  so their checks run; without the app it uses the workflow token, which starts no checks, and the pull request says
  to close and reopen it. A fix that cannot apply to `main` lands directly on the release line by pull request, whose
  description states why. A patch release is an annotated `vX.Y.Z` tag on the release line; a hotfix follows the same
  flow, expedited (ADR-1263).
- **Binary compatibility.** `AssemblyVersion` is pinned to `major` precision (all `1.*` share `1.0.0.0`), so patch and
  minor upgrades are drop-in within a major and different majors load side by side; `InformationalVersion` /
  `FileVersion` still carry the exact build.

## Publishing

- Packages (`.nupkg`) and portable symbols (`.snupkg`,
  [ADR-1003](docs/decisions/1003-the-family-versions-in-lockstep-from-one-version-json-and-ships-source-linked-symbol-packages.md))
  are published to [nuget.org](https://www.nuget.org) from a release's tag only, through the `Publish packages` workflow
  (`.github/workflows/publish-packages.yml`): a maintainer runs it from the Actions tab with **Use workflow from** set
  to the tag and the tag as its input, and approves the `nuget` environment. Its publishing job holds only a short-lived
  key from nuget.org trusted publishing, and it refuses a release whose packages are all published
  ([ADR-1302](docs/decisions/1302-the-main-branch-is-the-trunk-each-shipped-plan-is-a-release-tagged-on-it-release-lines-service-stable-versions-and-packages-use-trusted-publishing.md)).
- Until the first stable release the packages publish unsigned; from it, release packages are signed and RFC-3161
  timestamped so signatures outlive the certificate ([#184](https://github.com/NCodeGroup/Identity/issues/184)); verify
  with `dotnet nuget verify`.
- Each release publishes the host, management console and directory images to GHCR through the template's
  `Publish container image` workflow (`.github/workflows/publish-image.yml`), for `linux/amd64` and `linux/arm64`,
  checked, scanned, signed and attested, and then the host and directory charts through the template's
  `Publish Helm charts` workflow (`.github/workflows/publish-chart.yml`) and the host's OpenAPI document through the
  `Publish OpenAPI document` workflow (`.github/workflows/publish-openapi.yml`), at the release's version, once the
  release records every image and only for a tag whose commit `main` or a release line holds
  ([ADR-1505](docs/decisions/1505-every-release-publishes-the-host-console-and-directory-images-the-charts-and-the-openapi-document-at-its-version.md)).

## Definition of Done

The [`build/dod.ps1`](build/dod.ps1) script is the contract. It enforces:

- **CSharpier** formatting (`dotnet csharpier check .`).
- Restore + build on **net10**, with warnings-as-errors and vulnerability advisories as errors in CI.
- **Banned APIs** (`BannedApiAnalyzers`, `RS0030`) from `BannedSymbols.txt` — no `Newtonsoft.Json`, no sync-over-async —
  and from `BannedSymbols.Encoding.txt` in every project, tests included — no lenient text encodings and no .NET Base64,
  base64url or hexadecimal codecs (ADR-1266), and from `BannedSymbols.Buffers.txt` in every project but the test
  projects — no bare pools, `ArrayBufferWriter<T>` or `Sequence<T>` constructors (ADR-1266), and from
  `BannedSymbols.PropertyBag.txt` in every project, tests included — no property-bag factories (ADR-1518).
- **Public API surface guard** (`PublicApiAnalyzers`) — the declared surface in each packable project's
  `PublicAPI.{Shipped,Unshipped}.txt`.
- Tests with coverage — the full suite in the full gate; a pull request into `main` runs the affected tests (ADR-1263).
- Deterministic, source-linked builds.
