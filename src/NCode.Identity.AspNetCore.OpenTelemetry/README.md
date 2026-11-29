# NCode.Identity.AspNetCore.OpenTelemetry

The opt-in OpenTelemetry metrics registration of NCode.Identity for an ASP.NET Core host: every `NCode.Identity.*`
meter, the secure buffer pool's `NCode.Buffers` meter, and the ASP.NET Core, Kestrel, routing, diagnostics,
`System.Net.Http` and runtime meters, with a view that keeps only bounded attributes on the outbound-HTTP instruments.

## Registration

`services.AddOpenTelemetryMetrics(configuration)` registers the metrics pipeline. It adds the OTLP exporter only when an
OTLP endpoint is configured, so a host without a collector exports nothing.

Only a host references this package. Every other NCode.Identity package records through `System.Diagnostics.Metrics`
alone, and the build fails one that references the OpenTelemetry SDK, so a consumer of the libraries never receives the
SDK or an exporter with them.

## Related Packages

- `NCode.Identity.AspNetCore` holds the rest of a host's composition.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1197](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1197-telemetry-has-one-owner-per-signal-bounded-attributes-and-spans-that-mirror-their-histograms.md):
  telemetry has one owner per signal and bounded attributes.
- [Metrics](https://github.com/NCodeGroup/identity/blob/main/docs/metrics.md)
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
