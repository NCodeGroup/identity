# NCode.Jose.Time

The whole-second precision of the JWT and CWT `NumericDate`: `WithPrecisionInSeconds()` on `DateTime` and
`DateTimeOffset`, and `GetUtcNowWithPrecisionInSeconds()` and `GetTimestampWithPrecisionInSeconds()` on `TimeProvider`,
so a time a package writes equals the `NumericDate` it round-trips through.

## Registration

The package registers nothing: its types are extension methods. Code that reads the clock takes a `TimeProvider` from
dependency injection, which ASP.NET Core and the generic host register.

## Related Packages

- A foundation of the NCode.Jose product that any of its packages and any NCode.Identity package may reference
  ([ADR-1543](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1543-the-json-value-model-and-the-whole-second-time-helpers-go-with-ncode-jose-and-the-payload-serializer-and-periods-stay.md)).
- `NCode.Identity.Jwt` and `NCode.Identity.Cwt` validate token lifetimes with these values.
- `NCode.Identity.Time` holds the periods NCode.Identity's settings and tokens define.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
