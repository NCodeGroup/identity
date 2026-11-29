# NCode.Identity.OpenId.Client

An OAuth 2.0 and OpenID Connect protocol client for server-side callers, built on NCode.Identity's JOSE stack: provider
metadata and key set resolution, client authentication including mutual TLS, authorization requests with PAR, token and
token revocation requests, DPoP proofs and nonces, ID-token and logout-token validation, and validation of another
issuer's access tokens. Every HTTP call is bounded by a total and a per-attempt timeout, with bounded retries of safe
requests.

## Registration

`builder.AddOpenIdClientLibrary()` extends the `IServiceBuilder<JwtLibrary>` that `AddJwtLibrary()` returns and returns
`IServiceBuilder<OpenIdClientLibrary>`. On that builder, `AddOpenIdClientKeyRings(configuration)` loads the named key
rings of the top-level `KeyRings` section, from PEM files and from keys a key management service holds, when the host
starts, and `AddClientAuthenticator(…)` registers a client authentication method.

Logout-token validation records each handled token in the shared `IExpiringKeySet`, so the host registers a shared-state
adapter: the in-process one for one replica, Valkey for several.

## Related Packages

- `NCode.Identity.OpenId.Client.Abstractions` holds the contracts this package implements.
- `NCode.Identity.Jwt` is the JWT library it builds on, and `NCode.Identity.Bff` and
  `NCode.Identity.OpenId.GlobalDirectory` build on it.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1285](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1285-the-protocol-client-is-a-framework-free-library-over-the-familys-jose-stack-and-named-key-rings.md):
  the protocol client is a framework-free library over the family's JOSE stack and named key rings.
- [ADR-1286](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1286-the-protocol-client-binds-tokens-with-dpop-whenever-the-provider-supports-it.md):
  the protocol client binds tokens with DPoP whenever the provider supports it.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
