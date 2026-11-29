# NCode.Identity.OpenId.Persistence.Abstractions

The persisted models of NCode.Identity's OpenID Connect provider: platforms, teams, tenants, clients, resource servers
and their scopes, client grants, consents, grants, sessions, role assignments, federated identities, and the secrets and
settings each owner keeps, with the projections and resource contracts the stores and the management API share.

## Registration

The package holds models and contracts only and registers nothing: a persistence package, such as
`NCode.Identity.OpenId.Persistence.EntityFramework.Core`, registers the stores.

## Related Packages

- `NCode.Identity.OpenId.Persistence.EntityFramework.Core` persists these models.
- `NCode.Identity.Persistence.Abstractions` holds the store contracts.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1052](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1052-entity-framework-persistence-is-a-reusable-framework-that-domain-slices-plug-into.md):
  Entity Framework persistence is a reusable framework that domain slices plug into.
- [ADR-1018](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1018-tenant-selection-is-shared-and-tenant-bound-rows-are-scoped-at-the-persistence-layer.md):
  tenant-bound rows are scoped at the persistence layer.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
