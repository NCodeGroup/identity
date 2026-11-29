# NCode.Identity.OpenId.Accounts.Management.Abstractions

The contracts of NCode.Identity's local-account management: the requests and resources of the local-account endpoints,
the account creator and validator seams (`ILocalAccountCreator`, `ILocalAccountValidator`), and the audit event of a
changed account.

## Registration

The package holds contracts only and registers nothing: `AddLocalAccountManagement(…)` from
`NCode.Identity.OpenId.Accounts.Management` registers their implementations.

## Related Packages

- `NCode.Identity.OpenId.Accounts.Management` is the implementation.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1051](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1051-a-local-account-belongs-to-one-local-connection-behind-a-named-pluggable-store-seam.md):
  a local account belongs to one local connection behind a named, pluggable store seam.
- [ADR-1424](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1424-a-management-route-authorizes-at-the-node-it-names-before-it-reads-through-replaceable-validators.md):
  a management route authorizes at the node it names before it reads.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
