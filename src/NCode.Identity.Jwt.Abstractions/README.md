# NCode.Identity.Jwt.Abstractions

The contracts of NCode.Identity's JWT library: `IJwtEncoder` and `JwtEncodingParameters`, `IJwtValidator` with
`JwtValidationParameters`, its requirements (`TokenLifetimeRequirement`, `TokenTypeRequirement`, `ClaimValueRequirement`
and others) and `IJwtValidationHandler`, the decoded token (`DecodedJwt`, `UnverifiedJwt`), the validation result and
failure codes, and the `JwtLibrary` marker.

## Registration

The package holds contracts only and registers nothing: `AddJwtLibrary()` from `NCode.Identity.Jwt` registers their
implementations. `UseValidationKeys`, `UseDecryptionKeys` and `AddRequirement` build the parameters of one validation.

## Related Packages

- `NCode.Identity.Jwt` is the implementation.
- `NCode.Identity.Jose.Abstractions` holds the JOSE contracts these build on.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1154](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1154-jwts-are-validated-only-as-signed-tokens-by-requirements-and-handlers-under-the-callers-stated-policy.md):
  JWTs are validated only as signed tokens by requirements and handlers under the caller's stated policy.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
