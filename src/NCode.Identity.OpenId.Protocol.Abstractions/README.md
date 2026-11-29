# NCode.Identity.OpenId.Protocol.Abstractions

The OAuth 2.0 and OpenID Connect wire vocabulary of NCode.Identity: `OpenIdProtocol`, the names of the parameters, grant
types, response types, error codes, claims and metadata the specifications define, with the `AbsoluteUri` and `LocalUrl`
values. It depends on nothing, so the provider and the protocol client share one spelling of every name.

## Registration

The package registers nothing: it holds constants and values.

## Related Packages

- `NCode.Identity.OpenId.Abstractions`, the provider's contracts, and `NCode.Identity.OpenId.Client.Abstractions`, the
  protocol client's, both build on it.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1276](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1276-the-oauth-and-openid-connect-wire-vocabulary-lives-in-a-dependency-free-package.md):
  the OAuth and OpenID Connect wire vocabulary lives in a dependency-free package.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
