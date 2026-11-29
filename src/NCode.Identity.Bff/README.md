# NCode.Identity.Bff

The backend for frontend (BFF) of NCode.Identity: it makes an ASP.NET Core app the confidential OpenID Connect client of
its browser frontends, so the browser holds only an opaque `__Host-` cookie over an encrypted server-side session that
every replica sees, and never a token. It serves several frontends, each a `Bff:Frontends:<name>` entry that a
registered rule selects per request; maps each frontend's login, callback, user, logout and backchannel-logout
endpoints; applies anti-forgery and Fetch Metadata checks; and forwards remote APIs with the right token through YARP.

## Registration

`builder.AddBffLibrary(events)` extends the `IServiceBuilder<OpenIdClientLibrary>` that `AddOpenIdClientLibrary()`
returns, takes the `IServiceBuilder<EventsLibrary>` that `AddEventServices()` returns, and returns
`IServiceBuilder<BffLibrary>`; `AddBffConfiguration(configuration)` on it binds the `Bff` section. The host also
registers the shared-state adapters: the in-process ones for one replica, Valkey for several.

- `app.UseBff()` adds the BFF middleware, after CORS and before `UseAuthentication()` and `UseAuthorization()`.
- `endpoints.MapBffEndpoints()` maps each frontend's endpoints, and `MapBffRemoteApi(…)` forwards a remote API;
  `AddBffTransforms()` and `AsBffRemoteApis()` do the same for routes YARP configures.
- `AsBffApi()`, `AsBffPage()` and `AsBffHub()` mark a host's own endpoints, and `AddBffAccessTokenHandler(request)`
  attaches a token to an `HttpClient`'s calls.
- `app.UseBffSecurityHeaders()` opts in to the browser security headers, and each frontend can publish its client keys
  at `/bff/jwks`.

The host refuses to start when an endpoint's BFF metadata is incomplete. `services.AddIdentityBff(configuration)` from
`NCode.Identity.Bff.Server` composes all of this in one call.

## Related Packages

- `NCode.Identity.Bff.Abstractions` holds the contracts this package implements.
- `NCode.Identity.Bff.Server` is the turnkey composition root, and `NCode.Identity.Bff.Blazor` and
  `NCode.Identity.Bff.Blazor.Client` serve Blazor.
- `NCode.Identity.OpenId.Client` is the protocol client it builds on.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [Backend for frontend](https://github.com/NCodeGroup/identity/blob/main/docs/backend-for-frontend.md)
- [ADR-1290](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1290-the-bff-keeps-each-session-as-an-encrypted-server-side-record-under-a-cookie-handle.md):
  the BFF keeps each session as an encrypted server-side record under a cookie handle.
- [ADR-1381](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1381-the-bff-serves-client-and-exchanged-tokens-without-a-lease-and-forwards-remote-apis-through-yarp.md):
  the BFF serves client and exchanged tokens without a lease and forwards remote APIs through YARP.
- [ADR-1382](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1382-the-bffs-browser-security-headers-and-its-client-key-endpoint-are-each-opt-in-for-the-host.md):
  the BFF's browser security headers and its client key endpoint are each opt-in.
- [ADR-1433](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1433-a-bff-host-checks-every-endpoints-bff-metadata-at-start-and-again-whenever-the-endpoints-change.md):
  a BFF host checks every endpoint's BFF metadata at start.
- [ADR-1442](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1442-a-bff-serves-the-frontends-its-configuration-lists-each-selected-per-request-by-an-open-rule.md):
  a BFF serves the frontends its configuration lists, each selected per request by an open rule.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
