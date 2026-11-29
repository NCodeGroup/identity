# NCode.Identity.Jwt

JSON Web Tokens (RFC 7519) for NCode.Identity: the JWT encoder and validator over the family's JOSE library, with
built-in validation handlers for the token's lifetime, its type, claim values such as the issuer and audience,
assertions and certificate lifetimes. A token is accepted only as a signed token under the caller's stated algorithm,
key, type and lifetime policy.

## Registration

`builder.AddJwtLibrary()` extends the `IServiceBuilder<JoseLibrary>` that `AddJoseLibrary()` returns, registers
`IJwtEncoder`, `IJwtValidator` and the built-in validation handlers, and returns `IServiceBuilder<JwtLibrary>`.
`AddJwtValidationHandler<THandler>()` on that builder adds a handler of a requirement of your own.

```csharp
services.AddSecretsLibrary().AddJoseLibrary().AddJwtLibrary();
```

## Related Packages

- `NCode.Identity.Jwt.Abstractions` holds the contracts this package implements.
- `NCode.Identity.Jose` is the JOSE library it builds on, and `NCode.Identity.Jose.SdJwt` and
  `NCode.Identity.OpenId.Client` build on it.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1154](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1154-jwts-are-validated-only-as-signed-tokens-by-requirements-and-handlers-under-the-callers-stated-policy.md):
  JWTs are validated only as signed tokens by requirements and handlers under the caller's stated policy.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
