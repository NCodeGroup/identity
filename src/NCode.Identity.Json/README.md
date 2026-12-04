# NCode.Identity.Json

The JSON value model that JOSE, OAuth and OpenID Connect share across the NCode.Identity family: `NumericDate` coercion,
claim sets as object graphs, strict claim reads on `JsonElement` (`JsonElements`), the family's JSON converters and the
schema-versioned serializer of the payloads stored at rest as JSON.

A value a remote party sends, such as a `NumericDate` or a whole number, is read strictly through one set of readers
([ADR-1123](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1123-a-numericdate-and-a-whole-number-a-remote-party-sends-are-read-strictly-through-shared-readers.md)),
and a stored payload names its schema version, so a stored record that lacks a member its version wrote fails closed
([ADR-1395](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1395-grant-payloads-have-one-versioned-serializer-and-a-stored-record-missing-written-members-fails-closed.md)).

## Registration

`services.AddPersistedPayloadSerializer()` registers the `IPersistedPayloadSerializer` that writes and reads the
payloads stored at rest, and keeps one registered before it. It chains the `IPersistedPayloadUpcaster` steps registered
as an enumerable, one per schema version step. Everything else in the package is static readers, converters and
extension methods that need no registration.

## Related Packages

- Any NCode.Identity package may reference this one: it sits below every capability
  ([ADR-1500](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)).
- `NCode.Identity.Jwk`, `NCode.Identity.Jose` and `NCode.Identity.Jwt` build their key, token and claim models on it.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1266](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1266-binary-data-uses-bufferfactory-rentals-with-explicit-sensitivity-and-text-only-strict-encodings.md):
  text only through strict encodings, such as the strict base64url that `JsonElements` decodes a claim's bytes from.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
