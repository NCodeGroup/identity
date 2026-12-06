# 1545. The NCode.Jose packages carry the family's version until they move to their own repository

- **Status:** Accepted
- **Date:** 2026-12-03
- **Deciders:** NCode Group

## Context

The family versions every package, image and chart in lockstep from the root [`version.json`](../../version.json)
through Nerdbank.GitVersioning
([ADR-1003](1003-the-family-versions-in-lockstep-from-one-version-json-and-ships-source-linked-symbol-packages.md)). A
maintainer chooses the releases whose packages publish, and
[`build/package-version.ps1`](../../build/package-version.ps1) requires every package to carry the release tag's version
([ADR-1302](1302-the-main-branch-is-the-trunk-each-shipped-plan-is-a-release-tagged-on-it-release-lines-service-stable-versions-and-packages-use-trusted-publishing.md)).

Nerdbank.GitVersioning reads the nearest `version.json` above a project, so a second file versions the projects below it
apart, and their tags, notes, changelog, version check and publishing each need a second path.

A nuget.org version is permanent, and a package's versions rise.

## Decision

**The product's packages carry the family's version from the root `version.json` while they live in this repository, and
the product's repository starts its own version line above the newest version nuget.org lists for any of them.**

1. **One version.json.** No project of the product has a `version.json` of its own here: it releases, tags, checks and
   publishes with every other package.
2. **Publishing.** A release whose packages a maintainer publishes publishes the product's packages with the rest, under
   the names
   [NCodeGroup/Jose ADR-1538](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1538-the-jose-stack-is-the-ncode-jose-product-and-its-packages-are-named-for-the-specifications-they-implement.md)
   gives them once they carry those names.
3. **The product's own line.** The product's repository has a `version.json` of its own, and its first release raises
   the minor version of the newest version nuget.org lists for any of its packages, so each package's versions rise
   across the move. It stays pre-release, with a major version of 0, until its own first stable release.
4. **NCode.Identity takes the product's releases** from nuget.org through
   [`Directory.Packages.props`](../../Directory.Packages.props), as it takes NCode.Buffers.

## Options considered

- **A `version.json` of the product's own here.** Rejected: two release lines from one repository need a second tag
  scheme, notes, changelog, version check and publish path, all of which the product's repository holds once it exists.
- **The product's packages never published from here.** Rejected: an exception in the version check and the publish
  workflow for packages every published release carries.
- **The product's repository starting at 0.1.0.** Rejected: a version below the one nuget.org lists for the package.
- **The family's version until the move (chosen).**

## Consequences

- [#1018](https://github.com/NCodeGroup/identity/issues/1018) adds no `version.json`, and ADR-1003 holds unchanged while
  the product is here.
- The story that moves the product adds its `version.json` above the newest version its packages published at, and
  NCode.Identity then takes the product from nuget.org.
- Smell: a product project with a `version.json` of its own here, or a product release below a version nuget.org lists.

## References

- [ADR-1003](1003-the-family-versions-in-lockstep-from-one-version-json-and-ships-source-linked-symbol-packages.md) —
  the lockstep version
- [ADR-1302](1302-the-main-branch-is-the-trunk-each-shipped-plan-is-a-release-tagged-on-it-release-lines-service-stable-versions-and-packages-use-trusted-publishing.md)
  — the release tag and the version check
- [NCodeGroup/Jose ADR-1538](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1538-the-jose-stack-is-the-ncode-jose-product-and-its-packages-are-named-for-the-specifications-they-implement.md)
  — the product's package names
- [ADR-1544](1544-the-ncode-jose-packages-reference-only-each-other-and-an-allowed-set-of-packages-and-the-build-enforces-it.md)
  — the product's boundary
- [`version.json`](../../version.json) — the family's version
- [`build/package-version.ps1`](../../build/package-version.ps1) — the version check
- [#1018](https://github.com/NCodeGroup/identity/issues/1018) (builds this decision)
- [#1012](https://github.com/NCodeGroup/identity/issues/1012) (this decision)
