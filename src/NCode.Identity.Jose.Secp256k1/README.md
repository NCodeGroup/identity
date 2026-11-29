# NCode.Identity.Jose.Secp256k1

Opt-in secp256k1 support for NCode.Identity.Jose: the secp256k1 elliptic curve (JWK `crv` `secp256k1`) and the `ES256K`
JWS signature algorithm, ECDSA over secp256k1 with SHA-256 (RFC 8812), which accepts only keys on that curve.

## Registration

`builder.AddSecp256k1()` extends the `IServiceBuilder<JoseLibrary>` that `AddJoseLibrary()` returns. It registers the
curve and `ES256K` where the platform's cryptography supports the curve, and nothing where it does not, such as on
macOS. It is safe to call more than once.

## Related Packages

- `NCode.Identity.Jose` is the JOSE library this package extends.
- `NCode.Identity.Jose.EdDsa` is the other opt-in algorithm package.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1392](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1392-ecdsa-and-eddsa-algorithms-are-fully-specified-and-bound-to-their-curve-and-es256k-is-opt-in.md):
  ECDSA and EdDSA algorithms are fully specified and bound to their curve, and ES256K is opt-in.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
