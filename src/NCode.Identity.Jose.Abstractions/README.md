# NCode.Identity.Jose.Abstractions

The contracts of NCode.Identity's JOSE library: the algorithm model (`Algorithm`, `SignatureAlgorithm`,
`KeyManagementAlgorithm`, `AuthenticatedEncryptionAlgorithm`, `CompressionAlgorithm`) and its `IAlgorithmCollection`,
the signing, encryption and key-management credentials, `CompactJwt`, the JOSE serializer and encoder, DPoP proofs and
the JOSE exceptions.

## Registration

The package holds contracts only and registers nothing: `AddJoseLibrary()` from `NCode.Identity.Jose` registers their
implementations. A package that signs, encrypts or contributes an algorithm references this package rather than the
implementation.

## Related Packages

- `NCode.Identity.Jose` is the implementation.
- `NCode.Identity.Secrets.Abstractions` holds the secret keys the credentials carry.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1389](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1389-one-algorithm-name-serves-every-key-type-and-curve-it-declares-and-ecdh-es-agreements-are-registered.md):
  one algorithm name serves every key type and curve it declares.
- [ADR-1472](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1472-signing-and-content-key-unwrapping-are-asynchronous-from-the-jose-algorithm-to-every-caller.md):
  signing and content-key unwrapping are asynchronous from the algorithm to every caller.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
