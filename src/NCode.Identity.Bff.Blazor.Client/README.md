# NCode.Identity.Bff.Blazor.Client

The opt-in Blazor WebAssembly client of NCode.Identity's backend for frontend: an `AuthenticationStateProvider` seeded
from the user document the server persisted, or from a probe of the BFF's user endpoint, that follows the session. A
WebAssembly client never receives a token.

## Registration

`services.AddBffBlazorClient()`, called only in the WebAssembly project, returns
`IServiceBuilder<BffBlazorClientLibrary>` and removes any other `AuthenticationStateProvider` registration, so the BFF
session is the only source of the user. The host adds `AddBffAntiforgeryHeader()` to the `HttpClient` of each of its
calls to the frontend's BFF APIs. A server host composes `AddBffBlazorLibrary()` instead.

## Related Packages

- `NCode.Identity.Bff.Blazor` is the server's package.
- `NCode.Identity.Bff.Protocol.Abstractions` holds the names this client shares with the server.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [Backend for frontend](https://github.com/NCodeGroup/identity/blob/main/docs/backend-for-frontend.md)
- [ADR-1290](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1290-the-bff-keeps-each-session-as-an-encrypted-server-side-record-under-a-cookie-handle.md):
  the BFF keeps each session as an encrypted server-side record under a cookie handle.
- [ADR-1435](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1435-server-rendered-and-blazor-hosts-use-the-bff-session-through-pages-hubs-and-opt-in-packages.md):
  server-rendered and Blazor hosts use the BFF session through pages, hubs and opt-in packages.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
