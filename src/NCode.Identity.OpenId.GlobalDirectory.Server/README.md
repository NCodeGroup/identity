# NCode.Identity.OpenId.GlobalDirectory.Server

The global directory server of NCode.Identity: the store that reserves tenant and team identifiers platform-wide, places
tenants in cells and publishes team and platform documents, with the `directory/v1` API that serves it to the cells. The
directory issues and validates its own bearer tokens.

## Registration

`builder.AddOpenIdDirectoryServer(configuration)` extends the `IServiceBuilder<OpenIdClientLibrary>` that
`AddOpenIdClientLibrary()` returns, registers the store as the tenant, team, cell, platform and replicated-document
directories, runs a hosted service that deletes the expired tenant move offers every hour, and binds
`DirectoryServerOptions` strictly from the `DirectoryServer` section, which names the issuer, the control-plane cell and
that cell's root tenant and is validated when the host starts. `endpoints.MapDirectory()` maps the API.

The host registers the `IDbContextFactory<DirectoryDbContext>`, the JWT library, an `IExpiringKeySet` and an
`IPublicJwksReader`, and lists its host names in `AllowedHosts`.

## Related Packages

- `NCode.Identity.OpenId.GlobalDirectory.Abstractions` holds the directory ports this package implements.
- `NCode.Identity.OpenId.GlobalDirectory` is the cells' remote adapter of this API.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1411](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1411-a-platform-is-a-global-directory-over-independent-cells-and-a-cells-tenants-share-one-database.md):
  a platform is a global directory over independent cells, and a cell's tenants share one database.
- [ADR-1536](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1536-a-platforms-global-plane-is-a-standalone-directory-and-a-dedicated-control-plane-cell-and-every-other-cell-runs-and-is-managed-on-its-own.md):
  a platform's global plane is a standalone directory and a dedicated control-plane cell.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
