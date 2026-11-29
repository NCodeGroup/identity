# NCode.Identity.AspNetCore.Abstractions

The contracts of NCode.Identity's HTTP building blocks: the HTTP result contracts (`IResultProvider`,
`ISupportStatusCode`, `ISupportResponseHeaders`) and `HttpResultException`, `UriDescriptor`, the front-channel endpoint
metadata (`IFrontChannelEndpointMetadata`) and the endpoint gate (`IEndpointGate`).

## Registration

The package holds contracts only and registers nothing. `NCode.Identity.AspNetCore` implements them, and a package that
only describes its endpoints or results references this one instead.

## Related Packages

- `NCode.Identity.AspNetCore` is the implementation.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
