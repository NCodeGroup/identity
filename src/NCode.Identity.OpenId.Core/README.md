# NCode.Identity.OpenId.Core

The core of NCode.Identity's OpenID Connect provider: the request context and environments, tenant and team resolution
under the platform, the settings of every scope, messages and their serialization, errors and results, principal
resolution, the protection of stored secrets under each owner's master keys, tenant key provisioning and rollover, and
the mirror of the global directory a cell reads.

## Registration

`builder.AddOpenIdCoreLibrary(claimsBuilder, cryptographyBuilder)` extends the `IServiceBuilder<SettingsLibrary>` that
`services.AddSettingsLibrary()` returns. Its arguments, the builders that `AddClaimsLibrary()` and
`AddCryptographyLibrary()` return, prove that the claims and cryptography services are registered. It returns
`IServiceBuilder<OpenIdCoreLibrary>`, which `AddOpenIdAuthenticationLibrary(…)` and `AddOpenIdManagementLibrary()`
extend.

```csharp
var claims = services.AddClaimsLibrary();
var cryptography = services.AddCryptographyLibrary();
var core = services.AddSettingsLibrary().AddOpenIdCoreLibrary(claims, cryptography);
```

`services.AddIdentityServer()` from `NCode.Identity.Server` makes this call, and the rest of the composition, for you.

## Related Packages

- `NCode.Identity.OpenId.Abstractions` holds the contracts this package implements.
- `NCode.Identity.OpenId.Authentication` and `NCode.Identity.OpenId.Management` build the protocol endpoints and the
  management API on it.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1010](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1010-settings-merge-as-ceilings-and-floors-unset-lists-restrict-nothing-and-a-secure-baseline-supplies-defaults.md):
  settings merge as ceilings and floors over a secure baseline.
- [ADR-1018](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1018-tenant-selection-is-shared-and-tenant-bound-rows-are-scoped-at-the-persistence-layer.md):
  tenant selection is shared, and tenant-bound rows are scoped at the persistence layer.
- [Key rollover](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/key-rollover.md)
- [ADR-1411](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1411-a-platform-is-a-global-directory-over-independent-cells-and-a-cells-tenants-share-one-database.md):
  a platform is a global directory over independent cells.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
