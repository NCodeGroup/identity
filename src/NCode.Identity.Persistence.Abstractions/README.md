# NCode.Identity.Persistence.Abstractions

The persistence contracts of NCode.Identity: stores (`IStore`), the store manager and its factory and provider, paging
with protected cursors, concurrency tokens and the store-neutral `StoreConcurrencyException`, post-commit work, the
database role-name rule, the Postgres identifier quoting, the migration-history check, the Postgres connection's two
forms and the runtime role's grant statements, and the surrogate key generator with its UUIDv7 default.

## Registration

`services.AddSurrogateKeyGenerator()` registers the UUIDv7 default of `ISurrogateKeyGenerator`. The rest are contracts
that a persistence package implements, such as `AddEntityFrameworkPersistenceServices<TDbContext>()`, which returns the
`IServiceBuilder<StoreManagerLibrary>` this package marks.

## Related Packages

- `NCode.Identity.OpenId.Persistence.EntityFramework` is the Entity Framework implementation.
- `NCode.Identity.OpenId.Persistence.Abstractions` holds the OpenID provider's persisted models.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1517](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1517-internal-surrogate-keys-are-uuidv7-minted-in-process-behind-one-seam-and-never-reach-a-caller.md):
  internal surrogate keys are UUIDv7, minted in process behind one seam, and never reach a caller.
- [ADR-1018](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1018-tenant-selection-is-shared-and-tenant-bound-rows-are-scoped-at-the-persistence-layer.md):
  tenant-bound rows are scoped at the persistence layer.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
