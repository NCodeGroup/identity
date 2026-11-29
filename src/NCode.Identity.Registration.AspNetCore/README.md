# NCode.Identity.Registration.AspNetCore

Endpoint registration of NCode.Identity on ASP.NET Core: endpoint providers (`IEndpointProvider`), nested endpoint
groups (`IEndpointGroup`) and endpoint dispositions, which each library registers so that a host maps every endpoint
with one call.

## Registration

`services.AddEndpointGroupRouting()` registers the route builder that materializes the registered endpoint-group
hierarchy, and `endpoints.MapEndpointGroups()` maps it onto the host's pipeline.

## Related Packages

- `NCode.Identity.Registration` holds the service builder this package builds on.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1069](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1069-di-registration-proves-every-prerequisite-at-compile-time-through-marker-builders.md):
  DI registration proves every prerequisite at compile time.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
