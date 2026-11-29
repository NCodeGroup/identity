# NCode.Identity.OpenId.Authentication.Interactive

The opt-in interactive sign-in, consent and account surface of NCode.Identity's OpenID Connect provider, served from the
`apps/auth` single-page bundle beneath each tenant's route: the sign-in and consent pages the authorization endpoint
challenges into, a cookie scheme, antiforgery, and the end user's self-service pages, in the locales the host registers,
English first.

## Registration

`builder.AddInteractiveAuthentication(configuration, hostEnvironment)` extends the
`IServiceBuilder<OpenIdAuthenticationLibrary>` that `AddOpenIdAuthenticationLibrary(…)` returns. It binds
`InteractiveAuthenticationOptions` strictly from the `InteractiveAuthentication` section, registers the cookie scheme
and the surface's endpoint groups, which `MapEndpointGroups()` maps, and adds no middleware.
`AddInteractiveLocale(locale)` adds or rewords a UI locale.

The host supplies the `IInteractiveCredentialVerifier` that checks credentials, such as the local-account one
`AddLocalAccountInteractiveAuthentication(…)` registers, and orders `UseAntiforgery()` after `UseAuthentication()` and
`UseAuthorization()`.

## Related Packages

- `NCode.Identity.OpenId.Authentication.Interactive.Abstractions` holds the contracts this package implements and the
  seams the host fills.
- `NCode.Identity.OpenId.Accounts.Authentication` verifies credentials against local accounts.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1062](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1062-the-op-serves-an-opt-in-interactive-sign-in-and-consent-surface-with-a-pluggable-credential-verifier.md):
  the OP serves an opt-in interactive sign-in and consent surface with a pluggable credential verifier.
- [ADR-1533](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1533-an-end-user-verifies-an-email-address-resets-a-password-and-signs-in-with-a-second-factor-through-one-time-email-codes.md):
  an end user verifies an email address, resets a password and signs in with a second factor through one-time email
  codes.
- [ADR-1402](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1402-the-interactive-surface-renders-in-the-locale-the-request-prefers-among-the-registered-ui-locales.md):
  the interactive surface renders in the locale the request prefers.
- [Email codes](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/email-codes.md)
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
