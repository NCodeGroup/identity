# NCode.Identity.OpenId.Authentication

The protocol endpoints and grant handling of NCode.Identity's OpenID Connect provider: discovery and the JWKS document,
the authorization endpoint with pushed authorization requests, the token endpoint and its grant handlers, introspection,
revocation, UserInfo, end session and check session, device and backchannel authorization, and dynamic client
registration. Behind them sit client authentication with mutual TLS and DPoP, PKCE, consent, sessions, request admission
and rate limits, auditing and tenant usage.

The baseline is secure by default: every authorization code is bound to an S256 PKCE challenge
([ADR-1144](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1144-authorization-codes-are-bound-to-an-s256-pkce-challenge-unless-an-attested-client-uses-the-nonce.md)),
and a token is accepted only as a signed token under an explicit policy
([NCodeGroup/Jose ADR-1154](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1154-jwts-are-validated-only-as-signed-tokens-by-requirements-and-handlers-under-the-callers-stated-policy.md)).

## Registration

`builder.AddOpenIdAuthenticationLibrary(joseBuilder)` extends the `IServiceBuilder<OpenIdCoreLibrary>` that
`AddOpenIdCoreLibrary(…)` returns. Its argument, the builder that `AddJoseLibrary()` returns, proves that the JOSE
library is registered. It registers every endpoint and service and returns
`IServiceBuilder<OpenIdAuthenticationLibrary>`, which the opt-in interactive surface and the local-account capabilities
extend. `services.AddIdentityServer()` from `NCode.Identity.Server` makes this call for you.

The resource-owner password grant is answered as unsupported until a host opts in with
`AddLocalAccountAuthentication(…)` from `NCode.Identity.OpenId.Accounts.Authentication`.

## Related Packages

- `NCode.Identity.OpenId.Authentication.Abstractions` holds the contracts this package implements.
- `NCode.Identity.OpenId.Core` is the provider core it builds on, and `NCode.Identity.OpenId.Authentication.Interactive`
  adds the sign-in and consent surface.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1097](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1097-access-tokens-are-sender-constrained-by-dpop-or-mutual-tls-through-one-proof-of-possession-seam.md):
  access tokens are sender-constrained by DPoP or mutual TLS through one proof-of-possession seam.
- [ADR-1203](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1203-redirect-uris-are-matched-exactly-as-written-and-their-kinds-are-narrowed-by-settings.md):
  redirect URIs are matched exactly as written.
- [ADR-1314](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1314-protocol-endpoints-keep-the-http-methods-their-specifications-require.md):
  protocol endpoints keep the HTTP methods their specifications require.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
