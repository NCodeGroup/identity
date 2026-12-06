# NCode.Identity.Time

The periods NCode.Identity's settings and tokens define: the periods a timer accepts (`TimerPeriod`) and the span
between two instants, such as a token's lifetime (`TimePeriod`).

## Registration

The package registers nothing: its types are values.

## Related Packages

- Any NCode.Identity package may reference this one: it sits below every capability
  ([ADR-1500](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)).
  No package of the NCode.Jose product references it
  ([ADR-1543](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1543-ncode-identity-json-keeps-the-persisted-payload-serializer-and-ncode-identity-time-the-periods-over-ncode-jose-json-and-ncode-jose-time.md)).
- `NCode.Jose.Time` holds the whole-second `NumericDate` helpers.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1137](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1137-configuration-binds-strictly-and-every-option-timer-period-and-retention-is-validated-at-startup.md):
  every timer period and retention is validated when the host starts.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
