# NCode.Identity.OpenId.Authentication.Abstractions

The contracts of NCode.Identity's protocol endpoints and grant handling: client definitions and authentication (client
JWT credentials, key importers, mutual-TLS client certificates and their revocation sources), request admission, the
audit events of authorization, client authentication, token issuance and sessions, and the commands and handlers each
endpoint runs, with the `OpenIdAuthenticationLibrary` marker.

## Registration

The package holds contracts only and registers nothing: `AddOpenIdAuthenticationLibrary(…)` from
`NCode.Identity.OpenId.Authentication` registers their implementations. A package that adds a grant, a client
authentication method or a handler of an endpoint's command references this package.

## Related Packages

- `NCode.Identity.OpenId.Authentication` is the implementation.
- `NCode.Identity.OpenId.Abstractions` holds the provider contracts these build on.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1145](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1145-a-client-authenticates-only-with-its-registered-method-which-a-registered-descriptor-names.md):
  a client authenticates only with its registered method, which a registered descriptor names.
- [ADR-1400](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1400-client-certificate-revocation-is-checked-by-configured-sources-under-the-clients-revocation-mode.md):
  client certificate revocation is checked by configured sources.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
