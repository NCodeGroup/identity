# NCode.Identity.OpenId.Setup

The one-time setup of an NCode.Identity instance: the `/setup` wizard and the `setup` command, which create the root
global administrator through a one-time setup token, and the recovery of administrator access and sign-in.

## Registration

`builder.AddInstanceSetup(configuration, hostEnvironment)` extends the `IServiceBuilder<OpenIdManagementLibrary>` that
`AddOpenIdManagementLibrary()` returns, binds `SetupOptions` strictly from the `Setup` section, validated when the host
starts, and maps the `/setup` routes, served over HTTPS only, or also over plain HTTP from a loopback address when
`LocalDevelopment:Enabled` is on.

## Related Packages

- `NCode.Identity.OpenId.Setup.Abstractions` holds the contracts and options this package implements.
- `NCode.Identity.OpenId.Management` is the management library it extends.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1512](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1512-an-instance-is-set-up-once-through-a-one-time-setup-token-that-creates-a-root-global-administrator.md):
  an instance is set up once through a one-time setup token that creates a root global administrator.
- [First deployed instance](https://github.com/NCodeGroup/identity/blob/main/docs/first-deployed-instance.md)
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
