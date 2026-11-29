# NCode.Identity.SharedState

The state every replica of an NCode.Identity host sees, such as single-use proofs, rate-limit counters and cached
values, with the built-in in-process adapters, which are correct for a deployment that runs one replica.

## Registration

`services.AddSharedStateServices()` returns `IServiceBuilder<SharedStateLibrary>` and registers no adapter by itself. On
that builder, `AddInProcessExpiringKeySet()`, `AddInProcessExpiringCounterSet()`, `AddInProcessExpiringValueSet()`,
`AddInProcessExpiringIndexSet()` and `AddInProcessReplicaBroadcaster()` register the in-process adapters as defaults, so
an adapter registered before them, such as Valkey's, stays in force.

## Related Packages

- `NCode.Identity.SharedState.Abstractions` holds the contracts this package implements.
- `NCode.Identity.SharedState.Valkey` is the adapter for a deployment that runs several replicas.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1164](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1164-replicas-share-expiring-keys-values-and-indexes-through-ports-with-in-process-and-valkey-adapters.md):
  replicas share expiring keys, values and indexes through ports with in-process and Valkey adapters.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
