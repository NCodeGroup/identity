# NCode.Identity.Jose

JSON Object Signing and Encryption (JOSE) for NCode.Identity: JWS signing and JWE encryption in the compact
serialization, with detached JWS payloads, over the family's secret keys, with the RFC 7518 algorithms and ML-DSA built
in: RSA, ECDSA, HMAC and ML-DSA signatures; RSA-OAEP, AES key wrap, AES-GCM key wrap, direct, ECDH-ES and PBES2 key
management; AES-CBC-HMAC and AES-GCM content encryption; and DEFLATE compression. It also creates and validates DPoP
proofs.

Algorithms are registered data: each declares the key types and curves it serves, and a package adds one by registering
it, as the opt-in EdDSA and secp256k1 packages do.

## Registration

`builder.AddJoseLibrary()` extends the `IServiceBuilder<SecretsLibrary>` that `services.AddSecretsLibrary()` returns,
registers the JOSE serializer, encoder, credentials and default algorithms, and returns `IServiceBuilder<JoseLibrary>`,
which `AddJwtLibrary()`, `AddCoseLibrary()` and the opt-in algorithm packages extend.

```csharp
services.AddSecretsLibrary().AddJoseLibrary();
```

## Related Packages

- `NCode.Identity.Jose.Abstractions` holds the contracts this package implements.
- `NCode.Identity.Jose.EdDsa` and `NCode.Identity.Jose.Secp256k1` add opt-in algorithms, and `NCode.Identity.Jwt` builds
  JSON Web Tokens on this package.
- `NCode.Identity.Secrets` holds the secret keys that sign and encrypt.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1389](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1389-one-algorithm-name-serves-every-key-type-and-curve-it-declares-and-ecdh-es-agreements-are-registered.md):
  one algorithm name serves every key type and curve it declares.
- [ADR-1392](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1392-ecdsa-and-eddsa-algorithms-are-fully-specified-and-bound-to-their-curve-and-es256k-is-opt-in.md):
  ECDSA and EdDSA algorithms are fully specified and bound to their curve.
- [ADR-1118](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1118-ml-dsa-post-quantum-signatures-ship-in-the-core-libraries-over-the-bcl-mldsa-type.md):
  ML-DSA post-quantum signatures ship in the core libraries.
- [ADR-1176](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1176-dpop-proofs-are-created-and-validated-by-a-jose-service.md):
  DPoP proofs are created and validated by a JOSE service.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
