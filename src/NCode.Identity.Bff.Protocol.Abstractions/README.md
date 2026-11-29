# NCode.Identity.Bff.Protocol.Abstractions

The names NCode.Identity's backend for frontend and its Blazor WebAssembly client share: the BFF's endpoint paths, its
defaults, its claim types and the names of the user document. It depends on nothing, so the browser-side client takes no
server dependency.

## Registration

The package registers nothing: it holds constants.

## Related Packages

- `NCode.Identity.Bff` is the server, and `NCode.Identity.Bff.Blazor.Client` the WebAssembly client.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [Backend for frontend](https://github.com/NCodeGroup/identity/blob/main/docs/backend-for-frontend.md)
- [ADR-1290](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1290-the-bff-keeps-each-session-as-an-encrypted-server-side-record-under-a-cookie-handle.md):
  the BFF keeps each session as an encrypted server-side record under a cookie handle.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
