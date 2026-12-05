# NCode.Identity.Registration

The host composition contracts of NCode.Identity: `IStartupPrerequisite`, a step the host runs before any hosted service
and before an offline command, and `HealthCheckTags`, which groups the health checks a host maps to its probes. The
registration builder, `IServiceBuilder<TMarker>`, is the `NCode.Registration` package.

## Registration

The package registers nothing itself: a package registers an `IStartupPrerequisite` for a step every use of the host's
services needs first, and tags a health check a replica cannot serve without with `HealthCheckTags.Readiness`.

## Related Packages

- `NCode.Registration` holds `IServiceBuilder<TMarker>`, the library markers that prove each registration's
  prerequisites at compile time, and strict configuration binding.
- `NCode.Identity.Registration.AspNetCore` adds the endpoint registration on ASP.NET Core.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1541](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1541-the-registration-builder-is-ncode-registration-a-standalone-package-in-a-repository-of-its-own.md):
  the registration builder is NCode.Registration, a standalone package in a repository of its own.
- [ADR-1456](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1456-the-hosts-map-their-health-probes-through-one-general-helper.md):
  the hosts map their health probes through one general helper.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
