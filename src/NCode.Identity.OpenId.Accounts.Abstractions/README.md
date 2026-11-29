# NCode.Identity.OpenId.Accounts.Abstractions

The contracts of NCode.Identity's local accounts: the store seam (`ILocalAccountStore`, `ILocalAccountTransferStore`)
and its named-store catalog, the persisted account and its claims, the password hasher (`IPasswordHasher`), the sign-in
identifiers and their shadowing rules, the account length limits (`AccountMaxLengths`), and the `LocalAccountLibrary`
marker that the opt-in local-account capabilities require.

## Registration

`builder.AddLocalAccountStore(factory)` extends the `IServiceBuilder<StoreManagerLibrary>` of a persistence package and
registers a store of your own under the name a local connection's `store` option selects; it returns
`IServiceBuilder<LocalAccountLibrary>`. The stores the family ships register themselves the same way.

## Related Packages

- `NCode.Identity.OpenId.Persistence.EntityFramework.Accounts` and `NCode.Identity.OpenId.Accounts.AspNetIdentity` are
  the stores.
- `NCode.Identity.OpenId.Accounts.Authentication` and `NCode.Identity.OpenId.Accounts.Management` are the capabilities
  built on the store.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1051](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1051-a-local-account-belongs-to-one-local-connection-behind-a-named-pluggable-store-seam.md):
  a local account belongs to one local connection behind a named, pluggable store seam.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
