# NCode.Identity.Jose.EdDsa

Opt-in, clean-room OKP (RFC 8037) support for NCode.Identity.Jose: an OKP secret-key type for the Ed25519, Ed448, X25519
and X448 curves, the `EdDSA`, `Ed25519` and `Ed448` JWS signature algorithms (RFC 8032, RFC 9864), and ECDH-ES key
agreement over X25519 and X448 (RFC 7748), with no third-party cryptographic dependency.

## Registration

`builder.AddEdDsa()` extends the `IServiceBuilder<JoseLibrary>` that `AddJoseLibrary()` returns. It registers the OKP
key type, the signature algorithms and the X25519 and X448 key agreements, through which `ECDH-ES` and `ECDH-ES+A128KW`,
`+A192KW` and `+A256KW` accept OKP keys. It is safe to call more than once.

## Related Packages

- `NCode.Identity.Jose` is the JOSE library this package extends.
- `NCode.Identity.Jose.Secp256k1` is the other opt-in algorithm package.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1390](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1390-the-opt-in-eddsa-package-implements-ed25519-ed448-x25519-and-x448-clean-room-over-okp-keys.md):
  the opt-in EdDSA package implements Ed25519, Ed448, X25519 and X448 clean-room over OKP keys.
- [ADR-1392](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1392-ecdsa-and-eddsa-algorithms-are-fully-specified-and-bound-to-their-curve-and-es256k-is-opt-in.md):
  ECDSA and EdDSA algorithms are fully specified and bound to their curve.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
