# NCode.Identity.OpenId.Abstractions

The contracts of NCode.Identity's OpenID Connect provider: the request context (`OpenIdContext` and its factory and HTTP
feature), environments (`OpenIdEnvironment`), errors and exceptions (`IOpenIdErrorFactory`, `IOpenIdExceptionHandler`),
results and the response formatter, redirect URI kinds, security profiles and their ceilings, defaults and requirements,
and the tenant contracts: tenant planes, identifier rules, provisioning and seeding.

## Registration

The package holds contracts only and registers nothing: `AddOpenIdCoreLibrary(…)` from `NCode.Identity.OpenId.Core`
registers their implementations. A package that extends the provider, such as an endpoint, a grant handler or a security
profile, references this package.

## Related Packages

- `NCode.Identity.OpenId.Core` is the implementation.
- `NCode.Identity.OpenId.Protocol.Abstractions` holds the OAuth and OpenID Connect wire vocabulary these contracts use.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1010](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1010-settings-merge-as-ceilings-and-floors-unset-lists-restrict-nothing-and-a-secure-baseline-supplies-defaults.md):
  settings merge as ceilings and floors over a secure baseline.
- [ADR-1018](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1018-tenant-selection-is-shared-and-tenant-bound-rows-are-scoped-at-the-persistence-layer.md):
  tenant selection is shared, and tenant-bound rows are scoped at the persistence layer.
- [ADR-1148](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1148-a-scope-selects-security-profiles-that-accumulate-down-the-cascade-as-ceilings-defaults-and-requirements.md):
  a scope selects security profiles that accumulate down the cascade.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
