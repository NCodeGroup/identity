# NCode.Identity.OpenId.Accounts.Management

The local-account endpoints of NCode.Identity's management API: each connection's accounts under
`/api/tenants/{tenantId}/connections/{connectionId}/local-accounts`, the platform's accounts under
`/api/platform/local-accounts` on the control-plane cell, and the default account validator.

## Registration

`builder.AddLocalAccountManagement(localAccountStore)` extends the `IServiceBuilder<OpenIdManagementLibrary>` that
`AddOpenIdManagementLibrary()` returns and takes the `IServiceBuilder<LocalAccountLibrary>` a store returns, so it does
not compile without a store.

## Related Packages

- `NCode.Identity.OpenId.Accounts.Management.Abstractions` holds the wire contracts of these endpoints.
- `NCode.Identity.OpenId.Management` is the management API it extends.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1051](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1051-a-local-account-belongs-to-one-local-connection-behind-a-named-pluggable-store-seam.md):
  a local account belongs to one local connection behind a named, pluggable store seam.
- [ADR-1424](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1424-a-management-route-authorizes-at-the-node-it-names-before-it-reads-through-replaceable-validators.md):
  a management route authorizes at the node it names before it reads.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
