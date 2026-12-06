# NCode.Identity.Json

The schema-versioned serializer of the payloads NCode.Identity stores at rest as JSON (`IPersistedPayloadSerializer`,
`IPersistedPayloadUpcaster`, `PersistedPayloadVersionAttribute`), and the JSON converters only NCode.Identity uses
(`UriJsonConverter`, `DelegatingJsonConverter<TInterface, TImplementation>`).

A stored payload names its schema version, so a stored record that lacks a member its version wrote fails closed
([ADR-1395](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1395-grant-payloads-have-one-versioned-serializer-and-a-stored-record-missing-written-members-fails-closed.md)).

## Registration

`services.AddPersistedPayloadSerializer()` registers the `IPersistedPayloadSerializer` that writes and reads the
payloads stored at rest, and keeps one registered before it. It chains the `IPersistedPayloadUpcaster` steps registered
as an enumerable, one per schema version step. The converters need no registration.

## Related Packages

- Any NCode.Identity package may reference this one: it sits below every capability
  ([ADR-1500](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)).
  No package of the NCode.Jose product references it
  ([ADR-1543](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1543-ncode-identity-json-keeps-the-persisted-payload-serializer-and-ncode-identity-time-the-periods-over-ncode-jose-json-and-ncode-jose-time.md)).
- `NCode.Jose.Json` holds the JSON value model and the strict readers of JOSE, OAuth and OpenID Connect.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
