# NCode.Identity.Time

The time values the JWT, CWT and OAuth specifications and NCode.Identity's settings define: `NumericDate` whole-second
precision, the periods a timer accepts (`TimerPeriod`), the span between two instants (`TimePeriod`), and the
`DateTime`, `DateTimeOffset` and `TimeProvider` extensions that work in those units.

## Registration

The package registers nothing: its types are values and extension methods. Code that reads the clock takes a
`TimeProvider` from dependency injection, which ASP.NET Core and the generic host register.

## Related Packages

- Any NCode.Identity package may reference this one: it sits below every capability
  ([ADR-1500](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)).
- `NCode.Identity.Json` reads and writes `NumericDate` claims, and `NCode.Identity.Jwt` and `NCode.Identity.Cwt`
  validate token lifetimes with these values.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1137](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1137-configuration-binds-strictly-and-every-option-timer-period-and-retention-is-validated-at-startup.md):
  every timer period and retention is validated when the host starts.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
