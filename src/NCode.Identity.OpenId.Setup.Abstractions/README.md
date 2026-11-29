# NCode.Identity.OpenId.Setup.Abstractions

The contracts of NCode.Identity's instance setup: the setup, setup-token, administrator-recovery and sign-in-recovery
services, the setup wizard's requests and responses, and the `SetupOptions` with their root, automation, wizard,
management console and recovery sections.

## Registration

The package holds contracts only and registers nothing: `AddInstanceSetup(…)` from `NCode.Identity.OpenId.Setup`
registers their implementations.

## Related Packages

- `NCode.Identity.OpenId.Setup` is the implementation.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1512](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1512-an-instance-is-set-up-once-through-a-one-time-setup-token-that-creates-a-root-global-administrator.md):
  an instance is set up once through a one-time setup token that creates a root global administrator.
- [First deployed instance](https://github.com/NCodeGroup/identity/blob/main/docs/first-deployed-instance.md)
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
