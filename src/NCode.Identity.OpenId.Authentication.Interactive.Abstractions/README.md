# NCode.Identity.OpenId.Authentication.Interactive.Abstractions

The contracts of NCode.Identity's interactive sign-in surface: the seams a host or a capability fills
(`IInteractiveCredentialVerifier`, `IInteractivePasswordChanger`, `IInteractivePasswordResetter`,
`IInteractiveEmailVerifier`, `IInteractiveSignInCodeChallenge`) with their results and errors, the surface's options,
defaults and settings, and its locales (`InteractiveLocale`, `InteractiveMessages`).

## Registration

The package holds contracts only and registers nothing: `AddInteractiveAuthentication(…)` from
`NCode.Identity.OpenId.Authentication.Interactive` registers the surface, and a capability such as
`AddLocalAccountInteractiveAuthentication(…)` registers the seams.

## Related Packages

- `NCode.Identity.OpenId.Authentication.Interactive` is the implementation.
- `NCode.Identity.OpenId.Accounts.Authentication` implements the seams over local accounts.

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
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
