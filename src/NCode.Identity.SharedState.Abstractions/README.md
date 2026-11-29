# NCode.Identity.SharedState.Abstractions

The contracts of the state every replica of an NCode.Identity host sees: expiring key, counter, value and index sets
(`IExpiringKeySet`, `IExpiringCounterSet`, `IExpiringValueSet`, `IExpiringIndexSet`), the replica broadcaster and its
handlers, the shared-state options, and the `SharedStateLibrary` marker.

## Registration

The package holds contracts only and registers nothing: `AddSharedStateServices()` from `NCode.Identity.SharedState`
mints the marker, and an adapter package registers the adapters.

## Related Packages

- `NCode.Identity.SharedState` holds the in-process adapters, and `NCode.Identity.SharedState.Valkey` the Valkey
  adapters.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1164](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1164-replicas-share-expiring-keys-values-and-indexes-through-ports-with-in-process-and-valkey-adapters.md):
  replicas share expiring keys, values and indexes through ports with in-process and Valkey adapters.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
