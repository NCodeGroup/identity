# NCode.Identity.Server

The composition root of NCode.Identity's OpenID Connect provider: one call that registers the whole family in the order
its prerequisites need, the binding of the server's options from configuration, the frontend bootstrap document, the
deployment-safety checks and the host's offline commands. The deployable reference host, `NCode.Identity.OpenId.Host`,
is built on this package and isn't published.

## Registration

`services.AddIdentityServer()` registers events, background jobs, mail, shared state with its in-process adapters, Data
Protection, secrets and their persistence, JOSE, JWT, the protocol client, settings, claims, cryptography, and the
OpenID core, authentication and management libraries, and returns `IIdentityServerBuilder`, which exposes the builder of
each library for the opt-in capabilities. On it, `AddConfiguration(configuration)` binds the server's options and registers the KMS key wrappers and each configured remote key provider, and
`AddFrontendBootstrap(…)` publishes the frontend runtime bootstrap document.

```csharp
var server = builder.Services.AddIdentityServer();
server.AddConfiguration(builder.Configuration);
```

The host adds its storage, such as `AddEntityFrameworkCorePersistence<TDbContext>()`, its root key provider, and the
opt-in capabilities, such as the interactive surface, local accounts and instance setup.

## Related Packages

- `NCode.Identity.OpenId.Core`, `NCode.Identity.OpenId.Authentication` and `NCode.Identity.OpenId.Management` are the
  libraries it composes.
- `NCode.Identity.AspNetCore` holds the host hardening a host composes beside it.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [First deployed instance](https://github.com/NCodeGroup/identity/blob/main/docs/first-deployed-instance.md)
- [ADR-1370](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1370-a-host-runs-the-deployment-posture-unless-configured-for-local-development-and-always-names-its-root-key-provider.md):
  a host runs the deployment posture unless configured for local development and always names its root key provider.
- [ADR-1501](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1501-a-projects-top-level-folder-and-name-say-whether-it-ships-and-what-it-is.md):
  a project's top-level folder and name say whether it ships and what it is.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
