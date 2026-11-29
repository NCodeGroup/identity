# NCode.Identity.OpenId.Management.Abstractions

The contracts of NCode.Identity's management API: its wire contracts, the requests and resources of every endpoint under
the `NCode.Identity.OpenId.Management.Contracts` namespace, and the audit events each change records. A client of the
API, such as the management console, references this package for the shapes it sends and reads.

## Registration

The package holds contracts only and registers nothing: `AddOpenIdManagementLibrary()` from
`NCode.Identity.OpenId.Management` registers the API.

## Related Packages

- `NCode.Identity.OpenId.Management` is the implementation.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1424](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1424-a-management-route-authorizes-at-the-node-it-names-before-it-reads-through-replaceable-validators.md):
  a management route authorizes at the node it names before it reads.
- [ADR-1044](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1044-the-management-api-authenticates-its-own-access-tokens-and-a-configured-client-bootstraps-the-first-globaladmin.md):
  the management API authenticates its own access tokens.
- [ADR-1014](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1014-management-resources-carry-opaque-server-identifiers-and-list-one-keyset-page-at-a-time.md):
  management resources carry opaque server identifiers and list one keyset page at a time.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
