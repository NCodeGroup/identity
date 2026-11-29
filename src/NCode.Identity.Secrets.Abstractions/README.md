# NCode.Identity.Secrets.Abstractions

The contracts of NCode.Identity's secret keys: `SecretKey` and its kinds (`RsaSecretKey`, `EccSecretKey`,
`SymmetricSecretKey`, `AkpSecretKey`), key generation and import parameters, `ISecretKeyFactory`, `ISecretKeyCollection`
and its providers, the key type and curve catalogs (`ISecretKeyTypeCatalog`, `IEccCurveCatalog`), the remote-key
catalogs, and the `SecretsLibrary` marker.

## Registration

The package holds contracts only and registers nothing: `AddSecretsLibrary()` from `NCode.Identity.Secrets` registers
their implementations. A key type a package contributes is an `ISecretKeyTypeDescriptor` it registers.

## Related Packages

- `NCode.Identity.Secrets` is the implementation.
- `NCode.Identity.Jwk` holds the JSON Web Key model the key types publish their public halves in.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [Encryption at rest](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/encryption-at-rest.md)
- [Remote keys](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/remote-keys.md)
- [Key rollover](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/key-rollover.md)
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
