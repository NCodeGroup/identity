# NCode.Identity.OpenId.Accounts.Authentication

Sign-in against NCode.Identity's local accounts: the resource-owner password grant, the account-sourced UserInfo claims,
the refusal of a subject whose account is disabled or gone, and the interactive surface's credential verification,
password change and reset, email verification and email sign-in codes, with failed attempts limited per account.

## Registration

Both calls extend the `IServiceBuilder<OpenIdAuthenticationLibrary>` that `AddOpenIdAuthenticationLibrary(…)` returns
and take the `IServiceBuilder<LocalAccountLibrary>` a store returns, so neither compiles without a store:

- `AddLocalAccountAuthentication(localAccountStore)` enables the password grant, which is otherwise answered as
  unsupported, and the account-sourced UserInfo claims.
- `AddLocalAccountInteractiveAuthentication(localAccountStore, mailLibrary)` implements the interactive surface's seams
  over local accounts; it also takes the `IServiceBuilder<MailLibrary>` that sends the email codes.

## Related Packages

- `NCode.Identity.OpenId.Accounts.Abstractions` holds the store seam it reads.
- `NCode.Identity.OpenId.Authentication.Interactive` is the surface whose seams it fills, and `NCode.Identity.Mail`
  sends the email codes.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1051](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1051-a-local-account-belongs-to-one-local-connection-behind-a-named-pluggable-store-seam.md):
  a local account belongs to one local connection behind a named, pluggable store seam.
- [ADR-1533](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1533-an-end-user-verifies-an-email-address-resets-a-password-and-signs-in-with-a-second-factor-through-one-time-email-codes.md):
  one-time email codes verify an address, reset a password and complete a sign-in.
- [ADR-1237](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1237-failed-password-attempts-are-limited-per-account-and-a-refusal-costs-what-a-wrong-password-costs.md):
  failed password attempts are limited per account.
- [Email codes](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/email-codes.md)
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
