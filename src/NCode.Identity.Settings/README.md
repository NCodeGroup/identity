# NCode.Identity.Settings

The default implementation of NCode.Identity's settings: the setting descriptor and scope collections and their
providers, setting collections and their factories, and the setting serializer. Settings merge down the platform, team,
tenant, resource-server and client scopes as ceilings and floors over a secure baseline.

## Registration

`services.AddSettingsLibrary()` registers the settings services and returns `IServiceBuilder<SettingsLibrary>`, which
`AddOpenIdCoreLibrary(…)` extends. A package adds a setting or a scope by registering its descriptor.

## Related Packages

- `NCode.Identity.Settings.Abstractions` holds the contracts this package implements.
- `NCode.Identity.OpenId.Core` builds the OpenID provider on it.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1010](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1010-settings-merge-as-ceilings-and-floors-unset-lists-restrict-nothing-and-a-secure-baseline-supplies-defaults.md):
  settings merge as ceilings and floors, and a secure baseline supplies defaults.
- [ADR-1148](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1148-a-scope-selects-security-profiles-that-accumulate-down-the-cascade-as-ceilings-defaults-and-requirements.md):
  a scope selects security profiles that accumulate down the cascade.
- [ADR-1149](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1149-settings-declare-the-scopes-they-apply-to-and-the-scopes-are-a-registered-cascade.md):
  settings declare the scopes they apply to.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
