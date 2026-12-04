# NCode.Jose.Secrets

The key model of the NCode.Jose product: RSA, elliptic-curve, symmetric and AKP keys, their collections, providers and
factories, and the resolution of remote keys that a key management service holds. A key's private material stays
encrypted in memory under a key the library makes once per process, through `ISecretKeyMaterialProtector`; a host
replaces it by registering its own before `AddSecretsLibrary()`, and the package uses no ASP.NET Core Data Protection.

## Registration

`services.AddSecretsLibrary()` registers `ISecretKeyMaterialProtector`, `ISecretKeyFactory`,
`ISecretKeyCollectionFactory`, the secret key collection providers, and the remote-key catalogs and resolver, and
returns `IServiceBuilder<SecretsLibrary>`, which `AddJoseLibrary()` and `AddPersistenceLibrary()` extend. Its
registrations keep any made before them.

## Related Packages

- `NCode.Jose.Secrets.Abstractions` holds the contracts this package implements.
- `NCode.Identity.Secrets.Persistence` stores secrets under a key hierarchy, and `NCode.Identity.Jose` signs and
  encrypts with the keys.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [Encryption at rest](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/encryption-at-rest.md)
- [Remote keys](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/remote-keys.md)
- [Key rollover](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/key-rollover.md)
- [ADR-1474](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1474-a-remote-key-provider-is-described-by-data-and-reads-signs-and-decrypts-by-key-identifier.md):
  a remote key provider is described by data and reads, signs and decrypts by key identifier.
- [ADR-1540](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1540-a-secret-keys-private-material-stays-encrypted-in-memory-under-a-per-process-aes-gcm-key-behind-the-key-models-seam.md):
  a secret key's private material stays encrypted in memory under a per-process AES-GCM key behind the key model's seam.
- [ADR-1539](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1539-the-key-model-is-a-package-pair-of-ncode-jose-and-secrets-management-stays-in-ncode-identity-and-builds-on-it.md):
  the key model is a package pair of NCode.Jose, and secrets management stays in NCode.Identity and builds on it.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
