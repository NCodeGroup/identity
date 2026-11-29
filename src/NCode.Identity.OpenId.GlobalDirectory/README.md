# NCode.Identity.OpenId.GlobalDirectory

The remote adapter of NCode.Identity's global directory: the tenant, team, platform and cell directories of a cell that
reaches the directory service over HTTP, calling its `directory/v1` API with a client-credentials token that the
directory issues to the cell's machine client, and the validation of the management tokens a cell accepts from the
control plane.

## Registration

`builder.AddOpenIdDirectoryClient(configuration)` extends the `IServiceBuilder<OpenIdClientLibrary>` that
`AddOpenIdClientLibrary()` returns. When the `Directory:Url` setting is set, it registers the remote directories and
binds the `Directory` section strictly, validated when the host starts; otherwise it registers nothing, so a cell that
runs on its own keeps the local adapters. `AddConfiguration(…)` from `NCode.Identity.Server` makes this call for you.

## Related Packages

- `NCode.Identity.OpenId.GlobalDirectory.Abstractions` holds the directory ports this package implements.
- `NCode.Identity.OpenId.GlobalDirectory.Server` is the directory service it calls.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1411](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1411-a-platform-is-a-global-directory-over-independent-cells-and-a-cells-tenants-share-one-database.md):
  a platform is a global directory over independent cells, and a cell's tenants share one database.
- [ADR-1536](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1536-a-platforms-global-plane-is-a-standalone-directory-and-a-dedicated-control-plane-cell-and-every-other-cell-runs-and-is-managed-on-its-own.md):
  a platform's global plane is a standalone directory and a dedicated control-plane cell.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
