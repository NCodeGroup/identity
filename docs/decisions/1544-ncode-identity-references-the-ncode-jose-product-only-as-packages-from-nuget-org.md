# 1544. NCode.Identity references the NCode.Jose product only as packages from nuget.org

- **Status:** Accepted
- **Date:** 2026-12-06
- **Deciders:** NCode Group

## Context

NCode.Jose, the JOSE, JWT, JWK, COSE and CWT packages, the key model, its remote-key providers and the foundations
`NCode.Jose.Json` and `NCode.Jose.Time`, is a product of its own in NCodeGroup/Jose, which holds its code, decisions and
issues, publishes its packages to nuget.org
([NCodeGroup/Jose ADR-1538](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1538-the-jose-stack-is-the-ncode-jose-product-and-its-packages-are-named-for-the-specifications-they-implement.md))
and holds them to their own package boundary
([NCodeGroup/Jose ADR-1549](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1549-the-product-carries-identitys-banned-api-lists-four-analyzer-rules-and-allowed-package-check-as-copies-of-its-own.md)).

## Decision

**NCode.Identity references the NCode.Jose product only as packages from nuget.org, as any consumer does, and holds none
of its code.**

1. **Package references.** A project here references a product package with a `PackageReference` that
   [`Directory.Packages.props`](../../Directory.Packages.props) pins, never a `ProjectReference`.
2. **No copy.** No folder here holds a product project, test or benchmark; a change NCode.Identity needs in the product
   starts as an issue in NCodeGroup/Jose
   ([ADR-1502](1502-code-a-self-hoster-could-use-is-public-and-identity-holds-the-products-and-platforms-decisions.md)).
3. **Direction.** NCode.Identity's packages reference the product's, and no product package references NCode.Identity's.

## Options considered

- **Project references to a clone or submodule of NCodeGroup/Jose.** Rejected: a package published here would depend on a
  version nuget.org never listed.
- **A copy of the product's code here.** Rejected: two copies drift.
- **Packages from nuget.org (chosen).**

## Consequences

- Smell: a `ProjectReference` to a product project, or a product folder under `src/`, `tests/` or `benchmarks/`.

## References

- [NCodeGroup/Jose ADR-1538](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1538-the-jose-stack-is-the-ncode-jose-product-and-its-packages-are-named-for-the-specifications-they-implement.md)
  — the product's package names
- [NCodeGroup/Jose ADR-1549](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1549-the-product-carries-identitys-banned-api-lists-four-analyzer-rules-and-allowed-package-check-as-copies-of-its-own.md)
  — the product's package boundary
- [ADR-1502](1502-code-a-self-hoster-could-use-is-public-and-identity-holds-the-products-and-platforms-decisions.md) —
  where a product's code and decisions live
- [ADR-1545](1545-the-ncode-jose-packages-carry-the-familys-version-until-they-move-to-their-own-repository.md) — the
  product's releases
- [`Directory.Packages.props`](../../Directory.Packages.props) — the pins
- [#1012](https://github.com/NCodeGroup/identity/issues/1012) (this decision)
- [#1047](https://github.com/NCodeGroup/identity/issues/1047) (builds it)
