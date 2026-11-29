# NCode.Identity.Bff.Blazor

The opt-in Blazor server library of NCode.Identity's backend for frontend: an `AuthenticationStateProvider` that
revalidates a circuit's connection session and persists the user document for a WebAssembly client, and a circuit
handler that lets a circuit's access token handlers obtain tokens without an `HttpContext`. Blazor's interactive server
and WebAssembly render modes run over the same BFF session.

## Registration

`builder.AddBffBlazorLibrary()` extends the `IServiceBuilder<BffLibrary>` that `AddBffLibrary(…)` returns and returns
`IServiceBuilder<BffBlazorLibrary>`; it removes any other `AuthenticationStateProvider` registration. The host also
calls `AddRazorComponents()` and `AddCascadingAuthenticationState()`, maps its components with
`MapRazorComponents<App>().AsBffComponents()`, and adds `UseBff()` before `UseAuthentication()`, `UseAuthorization()`
and `UseAntiforgery()`.

## Related Packages

- `NCode.Identity.Bff` is the BFF library it extends.
- `NCode.Identity.Bff.Blazor.Client` is the WebAssembly client's package.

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
