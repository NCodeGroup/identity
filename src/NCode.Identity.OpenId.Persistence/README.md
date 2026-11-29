# NCode.Identity.OpenId.Persistence

This package holds no code of its own. It references `NCode.Identity.OpenId.Persistence.Abstractions`, the persisted
models of NCode.Identity's OpenID Connect provider, and the stores that persist them live in the Entity Framework
packages.

## Registration

The package registers nothing. A host registers its stores through
`NCode.Identity.OpenId.Persistence.EntityFramework.Core`'s `AddEntityFrameworkCorePersistence<TDbContext>()`.

## Related Packages

- `NCode.Identity.OpenId.Persistence.Abstractions` holds the persisted models.
- `NCode.Identity.OpenId.Persistence.EntityFramework` and its slices
  `NCode.Identity.OpenId.Persistence.EntityFramework.Core` and
  `NCode.Identity.OpenId.Persistence.EntityFramework.Accounts` hold the stores.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1052](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1052-entity-framework-persistence-is-a-reusable-framework-that-domain-slices-plug-into.md):
  Entity Framework persistence is a reusable framework that domain slices plug into.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
