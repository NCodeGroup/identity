# NCode.Identity.Cwt.Abstractions

The contracts of CBOR Web Tokens (CWT, RFC 8392) for NCode.Identity: the claims set (`CwtClaimsSet`) and its claim keys,
the issuer (`ICwtIssuer`) with its issuance parameters, the validator (`ICwtValidator`) with its fail-closed validation
parameters, result and failure codes, and the `CwtLibrary` marker.

## Registration

The package holds contracts only and registers nothing: `AddCwtLibrary()` from `NCode.Identity.Cwt` registers their
implementations.

## Related Packages

- `NCode.Identity.Cwt` is the implementation.
- `NCode.Identity.Cose.Abstractions` holds the COSE contracts these build on.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [COSE and CWT](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/cose-and-cwt.md)
- [ADR-1410](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1410-a-cwt-is-validated-fail-closed-and-its-claims-are-read-only-after-its-cose-layer-verifies.md):
  a CWT is validated fail-closed.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
