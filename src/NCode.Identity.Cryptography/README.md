# NCode.Identity.Cryptography

The default implementation of NCode.Identity's cryptography service: random bytes, random keys, hashing under the
framework's algorithm names and binary encoding as text, with the Base64Url, Base64 and hexadecimal binary encoders.

## Registration

`services.AddCryptographyLibrary()` registers `ICryptoService` and the binary encoders and returns
`IServiceBuilder<CryptographyLibrary>`, which `AddOpenIdCoreLibrary(…)` takes as a prerequisite. A further encoding is a
registered `IBinaryEncoder`.

## Related Packages

- `NCode.Identity.Cryptography.Abstractions` holds the contracts this package implements.
- `NCode.Identity.OpenId.Core` composes it.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1190](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1190-hashing-names-the-framework-algorithm-and-binary-encodings-are-registered-strategies.md):
  hashing names the framework algorithm, and binary encodings are registered strategies.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
