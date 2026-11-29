# NCode.Identity.Claims

The default implementation of NCode.Identity's claims serializer and claims service, which serialize and deserialize
claims, claims identities and claims principals, and copy claims between principals.

## Registration

`services.AddClaimsLibrary()` registers `IClaimsSerializer` and `IClaimsService` and returns
`IServiceBuilder<ClaimsLibrary>`, which `AddOpenIdCoreLibrary(…)` takes as a prerequisite.

## Related Packages

- `NCode.Identity.Claims.Abstractions` holds the contracts this package implements.
- `NCode.Identity.OpenId.Core` composes it.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
