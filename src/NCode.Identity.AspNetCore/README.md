# NCode.Identity.AspNetCore

The HTTP building blocks of NCode.Identity on ASP.NET Core: page and response security (Content-Security-Policy, icon
links, `no-store`), problem documents that ask the caller to wait, front-channel endpoint metadata, single-page bundles,
form reads, and the hardening every host composes: HTTPS-only transport, Strict-Transport-Security, trusted forwarded
headers, host filtering, health probes and HTTP logging that writes a body only for an endpoint that opts in.

## Registration

A host composes the pieces it needs on its `IServiceCollection`, each bound strictly from its configuration section and
validated when the host starts:

- `AddTransportSecurity(configuration)`: refuses to start unless Kestrel serves only HTTPS endpoints with a valid,
  strong certificate.
- `AddStrictTransportSecurity(configuration)` and `app.UseStrictTransportSecurity()`: the `StrictTransportSecurity`
  section's HSTS policy.
- `AddTrustedForwardedHeaders(configuration)` and `app.UseTrustedForwardedHeaders()`: honors `X-Forwarded-*` headers
  from the configured proxies only.
- `AddHostFilteringValidation(configuration)`: refuses an empty or `*` `AllowedHosts` outside local development.
- `AddServerHeaderSuppression()`: no response names the server software.
- `AddGuardedHttpLogging()`: HTTP logging that writes a body only for an endpoint that opts in, never a credential.
- `AddProxyClientCertificate(configuration)` and `app.UseProxyClientCertificate()`: requires a client certificate from
  the proxy in front of the host.
- `AddLocalDevelopmentOptions(configuration)`: the `LocalDevelopment` switch that relaxes these checks for a local
  inner-loop host, and never in Production.
- `endpoints.MapHealthProbes()`: the liveness and readiness probes.

## Related Packages

- `NCode.Identity.AspNetCore.Abstractions` holds the HTTP result and front-channel contracts this package implements.
- `NCode.Identity.AspNetCore.OpenTelemetry` is the opt-in metrics registration of a host.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1447](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1447-each-host-composes-forwarded-header-trust-and-strict-transport-security-from-one-general-package.md):
  each host composes forwarded-header trust and Strict-Transport-Security from this package.
- [ADR-1456](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1456-the-hosts-map-their-health-probes-through-one-general-helper.md):
  the hosts map their health probes through one helper.
- [ADR-1256](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1256-every-page-the-server-writes-has-a-strict-content-security-policy-and-is-framed-only-by-design.md):
  every page the server writes has a strict Content-Security-Policy.
- [ADR-1503](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1503-http-logging-writes-a-body-only-for-an-endpoint-that-opts-in-and-never-for-one-that-carries-credentials.md):
  HTTP logging writes a body only for an endpoint that opts in.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
