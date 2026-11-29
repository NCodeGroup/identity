# NCode.Identity.OpenId.Messages.Abstractions

The OpenID message model of NCode.Identity: `OpenIdMessage`, a typed view over a request's or a response's parameters
(`ParameterCollection`, `Parameter`), with the parameter loaders and parsers of strings, string lists and sets,
booleans, URIs, durations in seconds and dates.

## Registration

`builder.AddMessageFactory<TMessage>()` on any `IServiceBuilder` registers the default factory of a message type. The
parsers are static and need no registration.

## Related Packages

- `NCode.Identity.OpenId.Abstractions` holds the provider contracts the messages carry.
- `NCode.Identity.OpenId.Authentication` defines the protocol's request and response messages on this model.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
