# 1545. NCode.Identity takes the NCode.Jose product's releases through Directory.Packages.props

- **Status:** Accepted
- **Date:** 2026-12-06
- **Deciders:** NCode Group

## Context

The family versions NCode.Identity's packages, images and charts in lockstep from the root
[`version.json`](../../version.json)
([ADR-1003](1003-the-family-versions-in-lockstep-from-one-version-json-and-ships-source-linked-symbol-packages.md)).
NCodeGroup/Jose versions the product from its own `version.json`, above every version nuget.org listed for its packages
([NCodeGroup/Jose ADR-1547](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1547-ncode-joses-versions-start-at-0-1-0-above-every-version-nuget-org-lists-for-its-packages.md)).

## Decision

**NCode.Identity takes each NCode.Jose release from nuget.org by pinning every product package at that release in
`Directory.Packages.props`.**

1. **One release.** Every product package is pinned at one version, the newest stable one nuget.org lists when a plan
   takes it, also a package no project references.
2. **Taking a release is a plan.** A plan whose first step is `Take NCodeGroup/Jose <version>` raises the pins, and each
   pin of a dependency below the version a product package names; Dependabot's pull requests raise them as for any
   package.
3. **Two version lines.** `version.json` versions NCode.Identity's packages alone, and the product's versions are
   NCodeGroup/Jose's.

## Options considered

- **A version range.** Rejected: a restore takes a release no plan reviewed.
- **A pin per package.** Rejected: the packages reference each other at one release.
- **One pin per release (chosen).**

## Consequences

- Smell: product packages at two versions.

## References

- [NCodeGroup/Jose ADR-1547](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1547-ncode-joses-versions-start-at-0-1-0-above-every-version-nuget-org-lists-for-its-packages.md)
  — the product's version line
- [ADR-1003](1003-the-family-versions-in-lockstep-from-one-version-json-and-ships-source-linked-symbol-packages.md) —
  the lockstep version
- [ADR-1544](1544-ncode-identity-references-the-ncode-jose-product-only-as-packages-from-nuget-org.md) — the product as
  packages
- [`Directory.Packages.props`](../../Directory.Packages.props) — the pins
- [#1012](https://github.com/NCodeGroup/identity/issues/1012) (this decision)
- [#1047](https://github.com/NCodeGroup/identity/issues/1047) (builds it)
