# NCode.Identity.Bff.Abstractions

The contracts of NCode.Identity's backend for frontend: the session record, metadata, store (`IBffSessionStore`) and
validators, the connection session of a circuit or hub, the token requirements, requests and accessor
(`IBffTokenAccessor`), the login gate (`IBffLoginGate`), the endpoint attributes (`BffApiAttribute`,
`BffPageAttribute`), the audit events and problem types, and the `BffLibrary` marker.

## Registration

The package holds contracts only and registers nothing: `AddBffLibrary(…)` from `NCode.Identity.Bff` registers their
implementations. A host's own code reads a session or a token through these contracts.

## Related Packages

- `NCode.Identity.Bff` is the implementation.
- `NCode.Identity.Bff.Protocol.Abstractions` holds the names the server and the WebAssembly client share.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [Backend for frontend](https://github.com/NCodeGroup/identity/blob/main/docs/backend-for-frontend.md)
- [ADR-1290](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1290-the-bff-keeps-each-session-as-an-encrypted-server-side-record-under-a-cookie-handle.md):
  the BFF keeps each session as an encrypted server-side record under a cookie handle.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
