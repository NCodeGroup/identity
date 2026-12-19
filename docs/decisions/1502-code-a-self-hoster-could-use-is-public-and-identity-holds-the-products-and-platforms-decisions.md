# 1502. Code a self-hoster could use is public, and Identity holds the product's and platform's decisions

- **Status:** Accepted
- **Date:** 2026-12-06
- **Deciders:** NCode Group
- **Refines:** [project-template ADR-0010](project-template/0010-a-change-consumers-can-observe-is-decided-before-it-is-built.md)

## Context

The product has three audiences: consumers of the packages, self-hosters of the host and the platform, and the operators
of the managed offering. A repository's visibility and name tell a reader which part of the product is open, and a
package ID or an image name is permanent once it is published. On npm a scope belongs to whoever registered it, and the
NCode Group holds `@ncodegroup`.

[`NCodeGroup/identity-platform`](https://github.com/NCodeGroup/identity-platform) holds the hosted platform's
infrastructure as code in a public repository of its own
([ADR-1132](1132-platform-infrastructure-code-is-public-on-github-and-its-state-and-backups-live-in-aws.md)). It is made from the same project template as
this repository. The template makes each repository the home of its own decisions
([project-template ADR-0010](project-template/0010-a-change-consumers-can-observe-is-decided-before-it-is-built.md))
and pending work ([project-template ADR-0007](project-template/0007-pending-work-is-tracked-as-issues.md)), and its
merge-method record rules out squash merges
([project-template ADR-0013](project-template/0013-pull-requests-merge-with-a-merge-commit-or-by-rebasing.md)). The
platform's decisions build on the product's and cite them, and its work is planned beside the product's.

## Decision

**Code is public when a self-hoster could use it, and `Identity` holds the decisions and issues of the product and its
platform.** Anything in the private repository that a self-hoster would want belongs in a public one.

| Repository                     | Visibility | Holds |
| ------------------------------ | ---------- | ----- |
| `NCodeGroup/Identity`          | Public     | The NuGet packages (`src/`), the deployables (`hosts/`), the host, console and directory images, the host chart (`charts/ncode-identity-host`), the web apps' pnpm workspace (`frontend/`), and the decisions and issues of the product and its platform |
| `NCodeGroup/identity-platform` | Public     | The reusable OpenTofu modules, Kustomize components and stacks, and the live configuration for `lab` and `production` ([ADR-1132](1132-platform-infrastructure-code-is-public-on-github-and-its-state-and-backups-live-in-aws.md), [ADR-1133](1133-the-hosted-platform-runs-only-the-published-artifacts-it-offers-self-hosters.md)) |
| `NCodeGroup/identity-cloud`    | Private    | Only the managed offering's proprietary parts: billing and metering, sign-up, the customer portal, support tooling and private runbooks |

1. **The repositories.** The three repositories are the table above. `identity-cloud` is created with the managed
   offering's first proprietary code.
2. **The product's repository.** `Identity` is not library-only: the chart and the images change with the host, so they
   live beside it ([ADR-1133](1133-the-hosted-platform-runs-only-the-published-artifacts-it-offers-self-hosters.md)).
   The packages, hosts, images and chart version in lockstep from one `version.json`
   ([ADR-1003](1003-the-family-versions-in-lockstep-from-one-version-json-and-ships-source-linked-symbol-packages.md)),
   and the console image builds `frontend/`, whose private packages are never published. So `frontend/` and every
   package stay in `Identity`, at the first stable release and after it.
3. **Decisions.** `identity-platform` keeps no decision records and no issues of its own. Its `AGENTS.md` lists that as
   overriding project-template ADR-0010, ADR-0007 and ADR-0013 there, and its `docs/decisions/` holds only the
   template's records. A change `identity-platform`'s consumers can observe starts as an issue in `Identity` and is
   recorded as an ADR in `Identity`'s `docs/decisions/` before or with the platform pull request that builds it, so such
   a change takes two pull requests. `/analyze-decision` is not used there.
4. **Pending work.** `identity-platform`'s pending work is issues in `Identity`
   ([ADR-1306](1306-pending-work-is-tracked-as-github-issues-linked-by-address-in-repository-files.md)). Its
   `/ship-plan` files follow-ups here (`follow-ups: NCodeGroup/Identity`), and its pull requests end with
   `Closes NCodeGroup/Identity#<number>` or `Refs NCodeGroup/Identity#<number>`, so an issue here may be closed by a
   platform pull request.
5. **Merge method.** `identity-platform`'s `main` takes only squash merges with linear history, for the reasons this
   repository squash-merges
   ([ADR-1261](1261-the-main-branch-takes-only-reviewed-pull-requests-squash-merged-by-the-merge-queue-past-required-checks.md)):
   the pull request's conventional-commit title and description become the one commit, and agent attribution is
   avoided in both ([project-template ADR-0018](project-template/0018-agent-attribution-is-avoided-not-enforced.md)).
6. **The managed offering.** `identity-cloud` keeps its private decisions and issues itself. A decision about a public
   contract it relies on is recorded in `Identity`, so a proprietary part consumes only `Identity`'s public contracts.
7. **Naming.**
   - Repositories: a repository of .NET code is named for its root namespace, in the namespace's casing and without the
     leading `NCode.`, and every other repository in lowercase kebab case, product first: `Identity` for
     `NCode.Identity`, then `identity-platform` and `identity-cloud`
     ([NCodeGroup/.github ADR-1001](https://github.com/NCodeGroup/.github/blob/main/docs/decisions/1001-a-dotnet-repository-is-named-for-its-root-namespace-and-every-other-repository-in-lowercase.md)).
   - NuGet packages: `NCode.Identity.*`
     ([ADR-1500](1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)),
     under the `NCode` ID prefix the NCode Group holds on nuget.org.
   - The NCode.Jose product's packages: as
     [NCodeGroup/Jose ADR-1538](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1538-the-jose-stack-is-the-ncode-jose-product-and-its-packages-are-named-for-the-specifications-they-implement.md)
     names them.
   - The chart and the images: the chart `ncode-identity-host`, the images `ghcr.io/ncodegroup/ncode-identity-host`,
     `ghcr.io/ncodegroup/ncode-identity-management-console` and `ghcr.io/ncodegroup/ncode-identity-directory`.
   - npm workspace packages: the `@ncodegroup` scope the NCode Group holds, product first: the workspace root
     `@ncodegroup/identity-frontend`, the packages `@ncodegroup/identity-<package>` such as `@ncodegroup/identity-ui`
     and `@ncodegroup/identity-api`, and the apps `@ncodegroup/identity-app-<app>`. Every one is `"private": true`,
     resolves through `workspace:*` and is not published, and each name is one the NCode Group can publish under.
   - Domains: the domains are
     [ADR-1495](1495-the-hosted-platform-runs-customer-environments-as-tenants-on-production-under-the-ncodeid-net-platform-domain.md)'s.
8. **GitHub names.** Every link and reference spells a repository as its GitHub name, such as
   `https://github.com/NCodeGroup/Identity` and `NCodeGroup/Identity#760`. GitHub resolves a repository name without
   regard to case, so a link in any capitalization reaches the repository.
9. **NCode.Jose.** NCode.Jose is a product of its own whose code, decisions and issues are in
   [`NCodeGroup/Jose`](https://github.com/NCodeGroup/Jose), as NCode.Buffers' are in `NCodeGroup/Buffers`; a change
   NCode.Identity needs in it starts as an issue there, and NCode.Identity's decisions on how it uses the product stay
   here.

## Options considered

- **A library-only repository, with the chart and images in `identity-platform`.** Rejected: every host configuration
  change would span two repositories ([ADR-1133](1133-the-hosted-platform-runs-only-the-published-artifacts-it-offers-self-hosters.md)).
- **One private repository for the managed offering.** Rejected: self-hosters need the components, and
  [ADR-1132](1132-platform-infrastructure-code-is-public-on-github-and-its-state-and-backups-live-in-aws.md) makes the infrastructure public.
- **Separate repositories for the packages and the frontend at the first stable release.** Rejected: the packages
  version in lockstep from one `version.json`, and the console image builds `frontend/`.
- **Repository names that repeat the organization, such as `NCodeGroup/ncode-identity`.** Rejected: the organization
  already names the company.
- **Lowercase kebab case for every repository, this one included.** Rejected: NCodeGroup names a repository of .NET code
  for its root namespace
  ([NCodeGroup/.github ADR-1001](https://github.com/NCodeGroup/.github/blob/main/docs/decisions/1001-a-dotnet-repository-is-named-for-its-root-namespace-and-every-other-repository-in-lowercase.md)),
  so the repository of `NCode.Identity` is `Identity`, and its name and its package IDs can be found from each other.
- **npm names under a scope another party holds.** Rejected: that party can publish under it, so a dependency that
  misses the `workspace:` protocol would install its package.
- **Unscoped npm names, such as `identity-ui`.** Rejected: anyone can publish an unscoped name first.
- **npm names without the product, such as `@ncodegroup/ui`.** Rejected: the scope is the organization's, and another
  NCode product's frontend would want the same names.
- **The `@nidentity` scope.** Rejected: the product is NCode.Identity, and the fate of that organization is decided in
  [#752](https://github.com/NCodeGroup/Identity/issues/752).
- **Decisions and issues in `identity-platform`, as the template sets out.** Rejected: the platform's decisions build on
  the product's, so most records would link across repositories, and the work would be split across two queues that
  `/triage-issues` and `/run-issues` read separately.
- **Decisions here and issues in `identity-platform`.** Rejected: every issue would link a record in another
  repository, and a pull request here could not close the item it completes.
- **Decisions and issues both in `Identity` (chosen).** One index of decisions and one work queue for the product and
  the platform that hosts it.

## Consequences

- A self-hoster finds everything it runs in the two public repositories.
- A proprietary part of the managed offering consumes only `Identity`'s public contracts, and a change to such a
  contract is decided in `Identity`.
- A platform change that needs a decision takes two pull requests: the record in `Identity`, then the change in
  `identity-platform` that cites it.
- An issue in `Identity` may be completed by a pull request in `identity-platform`, which closes it with
  `Closes NCodeGroup/Identity#<number>`.
- Every link and reference spells a repository as its GitHub name; GitHub resolves a link in any capitalization to the
  same repository.
- Every npm workspace package is named under `@ncodegroup`, so a dependency that resolves from the registry by mistake
  reaches only a package the NCode Group published.

## References

- Issues [#760](https://github.com/NCodeGroup/Identity/issues/760),
  [#438](https://github.com/NCodeGroup/Identity/issues/438), [#860](https://github.com/NCodeGroup/Identity/issues/860)
  and [#959](https://github.com/NCodeGroup/Identity/issues/959).
- [NCodeGroup/.github ADR-1001](https://github.com/NCodeGroup/.github/blob/main/docs/decisions/1001-a-dotnet-repository-is-named-for-its-root-namespace-and-every-other-repository-in-lowercase.md),
  which names NCodeGroup's repositories.
- `identity-platform`'s [`AGENTS.md`](https://github.com/NCodeGroup/identity-platform/blob/main/AGENTS.md), which lists
  the overrides.
- [ADR-1003](1003-the-family-versions-in-lockstep-from-one-version-json-and-ships-source-linked-symbol-packages.md),
  [ADR-1064](1064-one-frontend-platform-of-shared-packages-and-thin-app-shells-serves-every-web-surface.md),
  [ADR-1132](1132-platform-infrastructure-code-is-public-on-github-and-its-state-and-backups-live-in-aws.md),
  [ADR-1133](1133-the-hosted-platform-runs-only-the-published-artifacts-it-offers-self-hosters.md),
  [ADR-1261](1261-the-main-branch-takes-only-reviewed-pull-requests-squash-merged-by-the-merge-queue-past-required-checks.md),
  [ADR-1306](1306-pending-work-is-tracked-as-github-issues-linked-by-address-in-repository-files.md),
  [ADR-1495](1495-the-hosted-platform-runs-customer-environments-as-tenants-on-production-under-the-ncodeid-net-platform-domain.md),
  [ADR-1500](1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md),
  [ADR-1501](1501-a-projects-top-level-folder-and-name-say-whether-it-ships-and-what-it-is.md)
