# NCode.Identity.OpenId.Accounts.AspNetIdentity

The local-account store of NCode.Identity over ASP.NET Core Identity: it adapts a host's `UserManager<TUser>` to the
local-account store seam, prefixes each normalized user name and email with the tenant's and the connection's
identifiers so they are unique per connection, and hashes and verifies a password's NFC form on both the adapter's and
the host's own Identity pages.

## Registration

`builder.AddAspNetIdentityLocalAccountStore<TUser>()` extends the `IServiceBuilder<StoreManagerLibrary>` of a
persistence package and returns `IServiceBuilder<LocalAccountLibrary>`; an optional argument names the store a local
connection's `store` option selects. `TUser` is an `IdentityUser` that implements `ITenantBoundUser`.

The host registers ASP.NET Core Identity itself (`AddIdentityCore<TUser>()` or `AddIdentity`) with its stores, and sizes
the user name and email columns to `AccountMaxLengths`; with Entity Framework Core, `HasTenantLookupLengths()` from
`NCode.Identity.OpenId.Accounts.AspNetIdentity.EntityFrameworkCore` does it.

## Related Packages

- `NCode.Identity.OpenId.Accounts.Abstractions` holds the store seam this package implements.
- `NCode.Identity.OpenId.Accounts.AspNetIdentity.EntityFrameworkCore` sizes the Entity Framework Core model's columns.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1051](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1051-a-local-account-belongs-to-one-local-connection-behind-a-named-pluggable-store-seam.md):
  a local account belongs to one local connection behind a named, pluggable store seam.
- [ADR-1238](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1238-a-password-is-hashed-and-verified-in-its-nfc-form-on-every-path.md):
  a password is hashed and verified in its NFC form on every path.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
