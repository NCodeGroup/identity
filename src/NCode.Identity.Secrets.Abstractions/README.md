# NCode.Identity.Secrets.Abstractions

The contracts of NCode.Identity's secrets management, over the key model of `NCode.Jose.Secrets.Abstractions`: key
wrapping under a root key (`IKeyWrapper`, `IReferencedKeyWrapper`, `WrappedKey`, `WrappedKeyCiphertext`,
`ReferencedKey`, `KeyAccess`, `KeyWrapperNames` and `KeyAccessClientCache<TClient>`), the one-way client-secret
verifiers (`SecretVerifier`, `ISecretVerifierScheme`, `ISecretVerifierSchemeCatalog`, `ISecretVerificationGate`,
`SecretVerifierSchemes` and `SecretVerificationResult`), and the deployment's key residency (`KeyResidencyOptions`).

## Registration

The package holds contracts only and registers nothing: `NCode.Identity.Secrets.Persistence` registers the local key
wrapper and the verifier schemes, and each key management service adapter registers its key wrapper.

## Related Packages

- `NCode.Jose.Secrets.Abstractions` holds the key model these contracts build on.
- `NCode.Identity.Secrets.Persistence` implements them and stores secrets under a key hierarchy.
- `NCode.Identity.Secrets.AwsKms`, `NCode.Identity.Secrets.AzureKeyVault` and `NCode.Identity.Secrets.GoogleCloudKms`
  wrap the root key in a key management service.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [Encryption at rest](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/encryption-at-rest.md)
- [ADR-1235](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1235-stored-secrets-and-grant-payloads-are-protected-by-a-key-hierarchy-under-an-external-root-key.md):
  stored secrets and grant payloads are protected by a key hierarchy under an external root key.
- [ADR-1539](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1539-secrets-management-is-ncode-identity-secrets-abstractions-over-the-ncode-jose-key-model-and-no-package-of-the-product-references-it.md):
  secrets management is NCode.Identity.Secrets.Abstractions over the NCode.Jose key model, and no package of the product
  references it.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
