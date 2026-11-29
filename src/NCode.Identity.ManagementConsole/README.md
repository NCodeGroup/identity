# NCode.Identity.ManagementConsole

The composition of NCode.Identity's management console host: the confidential-client BFF that serves only the console,
with a forwarder to the management API and one per configured cell, the console's bootstrap document, and the console's
bundle. The console in the browser holds no token and reads its session from its BFF. The deployable
`NCode.Identity.ManagementConsole.Host` is built on this package and isn't published.

## Registration

`services.AddManagementConsole(configuration)` composes the BFF from the `Bff` section, which must define the `mgmt`
frontend, and the console's own services from the `ManagementConsole` section, and returns `IManagementConsoleBuilder`.
`endpoints.MapManagementConsole()` maps the BFF endpoints, the management API forwarders, the bootstrap document, the
bundle's assets and the console's page.

## Related Packages

- `NCode.Identity.Bff.Server` is the BFF composition it builds on.
- `NCode.Identity.OpenId.Management.Abstractions` holds the contracts of the API it forwards to.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1437](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1437-the-management-console-is-a-confidential-client-whose-own-bff-host-serves-only-the-console.md):
  the management console is a confidential client whose own BFF host serves only the console.
- [ADR-1438](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1438-the-management-console-holds-no-token-and-reads-its-session-from-its-bff.md):
  the management console holds no token and reads its session from its BFF.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
