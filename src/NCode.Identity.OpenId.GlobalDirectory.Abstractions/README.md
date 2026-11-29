# NCode.Identity.OpenId.GlobalDirectory.Abstractions

The ports of NCode.Identity's global directory, which reserves tenant and team identifiers platform-wide, places each
tenant in a cell and publishes team and platform documents: the tenant, team, cell and platform directories
(`ITenantDirectory`, `ITeamDirectory`, `ICellDirectory`, `IPlatformDirectory`), the tenant placer and moves, the cell
identity and options, the control plane's options, the document appliers and the directory feed.

## Registration

The package holds contracts only and registers nothing. A cell registers the remote adapters with
`AddOpenIdDirectoryClient(…)` from `NCode.Identity.OpenId.GlobalDirectory`, the directory service registers its store
with `AddOpenIdDirectoryServer(…)` from `NCode.Identity.OpenId.GlobalDirectory.Server`, and a cell that runs on its own
keeps the local adapters `NCode.Identity.OpenId.Core` registers.

## Related Packages

- `NCode.Identity.OpenId.GlobalDirectory` is the remote adapter, and `NCode.Identity.OpenId.GlobalDirectory.Server` the
  directory service.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1411](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1411-a-platform-is-a-global-directory-over-independent-cells-and-a-cells-tenants-share-one-database.md):
  a platform is a global directory over independent cells, and a cell's tenants share one database.
- [ADR-1536](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1536-a-platforms-global-plane-is-a-standalone-directory-and-a-dedicated-control-plane-cell-and-every-other-cell-runs-and-is-managed-on-its-own.md):
  a platform's global plane is a standalone directory and a dedicated control-plane cell.
- [Tenant move](https://github.com/NCodeGroup/identity/blob/main/docs/tenant-move.md)
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
