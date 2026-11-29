# NCode.Identity.Claims.Abstractions

The contracts of NCode.Identity's claims: the claims serializer (`IClaimsSerializer`) with its serializable claim,
identity and principal (`SerializableClaim`, `SerializableClaimsIdentity`, `SerializableClaimsPrincipal`), the claims
service (`IClaimsService`) and the `ClaimsLibrary` marker.

## Registration

The package holds contracts only and registers nothing: `AddClaimsLibrary()` from `NCode.Identity.Claims` registers
their implementations.

## Related Packages

- `NCode.Identity.Claims` is the implementation.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
