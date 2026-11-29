# NCode.Identity.OpenId.Persistence.EntityFramework

The reusable Entity Framework Core persistence framework of NCode.Identity: the shared `OpenIdDbContext`, the model
contributors (`IOpenIdModelContributor`) and save-changes interceptors that schema slices plug in, the tenant scoping of
tenant-bound entities, the surrogate key generator, the page cursor protector and the store manager's unit of work.

## Registration

`services.AddEntityFrameworkPersistenceServices<TDbContext>()` registers the framework and returns
`IServiceBuilder<StoreManagerLibrary>`. A schema slice registers each of its stores with
`AddStore<TDbContext, TService, TImplementation>()`, so they share the framework's unit of work. The host also registers
the `DbContext` itself and the slices whose stores it needs.

## Related Packages

- `NCode.Identity.OpenId.Persistence.EntityFramework.Core` and
  `NCode.Identity.OpenId.Persistence.EntityFramework.Accounts` are the schema slices.
- `NCode.Identity.Persistence.Abstractions` holds the store contracts it implements.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1052](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1052-entity-framework-persistence-is-a-reusable-framework-that-domain-slices-plug-into.md):
  Entity Framework persistence is a reusable framework that domain slices plug into.
- [ADR-1018](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1018-tenant-selection-is-shared-and-tenant-bound-rows-are-scoped-at-the-persistence-layer.md):
  tenant-bound rows are scoped at the persistence layer.
- [ADR-1517](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1517-internal-surrogate-keys-are-uuidv7-minted-in-process-behind-one-seam-and-never-reach-a-caller.md):
  internal surrogate keys are UUIDv7 and never reach a caller.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
