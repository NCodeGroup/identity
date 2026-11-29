# NCode.Identity.OpenId.Client.Abstractions

The contracts of NCode.Identity's OAuth 2.0 and OpenID Connect protocol client: the provider metadata and key set
resolvers, the client registration and authenticator, the authorization request, token and token revocation clients with
their requests (authorization code, client credentials, refresh token, token exchange), the DPoP proof factory, the
ID-token, logout-token and issuer access-token validators, the key ring provider, and the `OpenIdClientLibrary` marker.

## Registration

The package holds contracts only and registers nothing: `AddOpenIdClientLibrary()` from `NCode.Identity.OpenId.Client`
registers their implementations.

## Related Packages

- `NCode.Identity.OpenId.Client` is the implementation.
- `NCode.Identity.OpenId.Protocol.Abstractions` holds the wire vocabulary it shares with the provider.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1285](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1285-the-protocol-client-is-a-framework-free-library-over-the-familys-jose-stack-and-named-key-rings.md):
  the protocol client is a framework-free library over the family's JOSE stack and named key rings.
- [ADR-1286](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1286-the-protocol-client-binds-tokens-with-dpop-whenever-the-provider-supports-it.md):
  the protocol client binds tokens with DPoP whenever the provider supports it.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
