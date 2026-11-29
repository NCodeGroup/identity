# NCode.Identity.Registration

The registration builder of NCode.Identity: `IServiceBuilder<TMarker>`, which every `Add…Library()` call returns, with
library markers that prove each registration's prerequisites at compile time; strict configuration binding, which stops
a host on a configuration key that maps to no option; `IStartupPrerequisite`, a step the host runs before any hosted
service and before an offline command; and `HealthCheckTags`, which groups the health checks a host maps to its probes.

## Registration

A library's registration extends the builder of the library it needs, so a call compiles only once its prerequisites are
registered. For example, `services.AddSecretsLibrary()` returns `IServiceBuilder<SecretsLibrary>`, and
`AddJoseLibrary()` extends that builder and returns `IServiceBuilder<JoseLibrary>`.

The package registers nothing itself: each library's registration records its marker with `AddRegistrationMarker`.

## Related Packages

- `NCode.Identity.Registration.AspNetCore` adds the endpoint registration on ASP.NET Core.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1069](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1069-di-registration-proves-every-prerequisite-at-compile-time-through-marker-builders.md):
  DI registration proves every prerequisite at compile time through marker builders.
- [ADR-1001](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1001-behavior-is-a-service-a-strategy-collection-or-a-mediator-seam-chosen-by-one-ladder.md):
  behavior is a service, a strategy collection or a mediator seam.
- [ADR-1137](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1137-configuration-binds-strictly-and-every-option-timer-period-and-retention-is-validated-at-startup.md):
  configuration binds strictly and is validated at startup.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
