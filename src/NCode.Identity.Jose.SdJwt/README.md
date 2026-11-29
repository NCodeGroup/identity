# NCode.Identity.Jose.SdJwt

Opt-in Selective Disclosure for JWTs (SD-JWT, RFC 9901) for NCode.Identity: issuance with salted claim digests and
decoys, holder presentation with Key Binding JWTs, verification with recursive disclosure resolution, and the SD-JWT VC
profile (`dc+sd-jwt`, `vct`, status) as data.

## Registration

`builder.AddSdJwt()`, or `builder.AddSdJwt(options => …)` to configure `SdJwtOptions`, extends the
`IServiceBuilder<JwtLibrary>` that `AddJwtLibrary()` returns. It registers `ISdJwtIssuer`, `ISdJwtHolder` and
`ISdJwtVerifier`, the `sha-256`, `sha-384` and `sha-512` digest algorithms and the `jwk` confirmation-key resolver, with
options validated when the host starts. It is safe to call more than once.

## Related Packages

- `NCode.Identity.Jwt` is the JWT library whose validator the verifier runs over.
- `NCode.Identity.Jose` signs and verifies the issuer-signed JWT and the Key Binding JWT.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [Selective disclosure](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/selective-disclosure.md)
- [ADR-1405](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1405-selective-disclosure-jwts-are-an-opt-in-package-that-issues-presents-and-verifies-over-the-jwt-validator.md):
  selective disclosure JWTs are an opt-in package that issues, presents and verifies over the JWT validator.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
