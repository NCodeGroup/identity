# NCode.Identity.SharedState.Valkey

The opt-in Valkey adapter of NCode.Identity's shared state, for a deployment that runs several replicas: the expiring
key, counter, value and index sets and the replica broadcaster over one Valkey server, with a `valkey` readiness health
check.

## Registration

`builder.AddValkey(configuration)` extends the `IServiceBuilder<SharedStateLibrary>` that `AddSharedStateServices()`
returns. It reads the connection from the `ConnectionStrings:valkey` connection string or from the parts under the
`ValkeyConnection` section, binds the `Valkey` section strictly, and registers every Valkey adapter. Without a
connection it registers nothing, and the adapters registered before it stay in force.

## Related Packages

- `NCode.Identity.SharedState` is the shared-state library this package extends.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1164](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1164-replicas-share-expiring-keys-values-and-indexes-through-ports-with-in-process-and-valkey-adapters.md):
  replicas share expiring keys, values and indexes through ports with in-process and Valkey adapters.
- [ADR-1510](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1510-the-host-chart-passes-a-valkey-servers-address-and-password-as-parts-and-the-adapter-assembles-the-connection.md):
  the host chart passes a Valkey server's address and password as parts, and the adapter assembles the connection.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
