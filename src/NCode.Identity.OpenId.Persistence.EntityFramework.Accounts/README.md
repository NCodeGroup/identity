# NCode.Identity.OpenId.Persistence.EntityFramework.Accounts

The local-account schema slice of NCode.Identity's Entity Framework persistence: the generic Entity Framework
local-account store, and the model contributor that adds the account entities to the shared `OpenIdDbContext`.

## Registration

`builder.AddLocalAccountEntityFramework()` extends the `IServiceBuilder<StoreManagerLibrary>` that
`AddEntityFrameworkCorePersistence<TDbContext>()` returns, registers the store and the model contributor, and returns
`IServiceBuilder<LocalAccountLibrary>`; an optional argument names the store a local connection's `store` option
selects. The store hashes passwords with the `IPasswordHasher` the host registers, such as `AddDefaultPasswordHasher()`
from `NCode.Identity.OpenId.Accounts`.

## Related Packages

- `NCode.Identity.OpenId.Persistence.EntityFramework` is the framework this slice plugs into.
- `NCode.Identity.OpenId.Accounts.Abstractions` holds the store seam it implements, and `NCode.Identity.OpenId.Accounts`
  the default hasher.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1051](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1051-a-local-account-belongs-to-one-local-connection-behind-a-named-pluggable-store-seam.md):
  a local account belongs to one local connection behind a named, pluggable store seam.
- [ADR-1052](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1052-entity-framework-persistence-is-a-reusable-framework-that-domain-slices-plug-into.md):
  Entity Framework persistence is a reusable framework that domain slices plug into.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
