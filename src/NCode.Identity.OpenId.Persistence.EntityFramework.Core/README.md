# NCode.Identity.OpenId.Persistence.EntityFramework.Core

The core OpenID schema slice of NCode.Identity's Entity Framework persistence: the entities of platforms, teams,
tenants, clients, resource servers, scopes, grants, consents, role assignments, secrets and master keys, audit records
and streams, and directory checkpoints, with the stores that read and write them.

## Registration

`services.AddEntityFrameworkCorePersistence<TDbContext>()` registers the persistence framework, the core model
contributor, the core stores and the schema-versioned serializer of the payloads they store as JSON, and returns the
`IServiceBuilder<StoreManagerLibrary>` that the local-account store slices extend. The host also registers the
`DbContext` itself.

## Related Packages

- `NCode.Identity.OpenId.Persistence.EntityFramework` is the framework this slice plugs into.
- `NCode.Identity.OpenId.Persistence.EntityFramework.Accounts` is the local-account slice.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1052](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1052-entity-framework-persistence-is-a-reusable-framework-that-domain-slices-plug-into.md):
  Entity Framework persistence is a reusable framework that domain slices plug into.
- [ADR-1073](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1073-one-postgresql-database-holds-the-hosts-schema-and-key-ring-migrated-by-a-worker-and-drift-checked.md):
  one PostgreSQL database holds the host's schema and key ring.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
