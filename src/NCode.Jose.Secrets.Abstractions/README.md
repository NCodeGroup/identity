# NCode.Jose.Secrets.Abstractions

The contracts of the key model that the JOSE, JWT, COSE and CWT libraries sign, encrypt and agree with: `SecretKey` and
its kinds (`RsaSecretKey`, `EccSecretKey`, `SymmetricSecretKey`, `AkpSecretKey`), key generation and import parameters,
`ISecretKeyFactory`, `ISecretKeyMaterialProtector`, which protects a key's private material in memory,
`ISecretKeyCollection` and its providers, the key type and curve catalogs (`ISecretKeyTypeCatalog`, `IEccCurveCatalog`),
the remote-key contracts (`IRemoteSecretKey`, `IRemoteKeyProvider`, `IRemoteKeyResolver` and their catalogs), and the
`SecretsLibrary` marker.

## Registration

The package holds contracts only and registers nothing: `AddSecretsLibrary()` from `NCode.Jose.Secrets` registers
their implementations. A key type a package contributes is an `ISecretKeyTypeDescriptor` it registers.

## Related Packages

- `NCode.Jose.Secrets` is the implementation.
- `NCode.Identity.Jwk` holds the JSON Web Key model the key types publish their public halves in.
- `NCode.Identity.Secrets.Abstractions` holds secrets management over the key model: key wrapping, the client-secret
  verifiers and key residency.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [Remote keys](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/remote-keys.md)
- [Key rollover](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/key-rollover.md)
- [ADR-1539](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1539-the-key-model-is-a-package-pair-of-ncode-jose-and-secrets-management-stays-in-ncode-identity-and-builds-on-it.md):
  the key model is a package pair of NCode.Jose, and secrets management stays in NCode.Identity and builds on it.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
