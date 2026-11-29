# NCode.Identity.Secrets.Persistence.Abstractions

The contracts of NCode.Identity's stored secrets: `PersistedSecret` and its owners, the generation and import requests,
`ISecretGenerator`, `ISecretImporter`, `ISecretSerializer`, the protection contracts (`ISecretProtector`,
`IMasterKeyStore`, `SecretProtectionOptions`, recovery keys), the remote-secret destroyer, and the
`SecretPersistenceLibrary` marker.

## Registration

The package holds contracts only and registers nothing: `AddPersistenceLibrary()` from
`NCode.Identity.Secrets.Persistence` registers their implementations.

## Related Packages

- `NCode.Identity.Secrets.Persistence` is the implementation.
- `NCode.Identity.Persistence.Abstractions` holds the store contracts these build on.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [Encryption at rest](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/encryption-at-rest.md)
- [ADR-1235](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1235-stored-secrets-and-grant-payloads-are-protected-by-a-key-hierarchy-under-an-external-root-key.md):
  stored secrets are protected by a key hierarchy under an external root key.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
