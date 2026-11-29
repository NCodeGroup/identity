# NCode.Identity.OpenId.Accounts

The default password hasher of NCode.Identity's local accounts: PBKDF2, configured by `PasswordHasherOptions`, which
hashes and verifies a password in its NFC form.

## Registration

`services.AddDefaultPasswordHasher()` registers the PBKDF2 `IPasswordHasher`. A host that registers another
`IPasswordHasher` before this call, such as one backed by ASP.NET Core Identity, keeps it. The Entity Framework
local-account store hashes and verifies passwords with the hasher the host registers.

## Related Packages

- `NCode.Identity.OpenId.Accounts.Abstractions` holds the contracts this package implements.
- `NCode.Identity.OpenId.Persistence.EntityFramework.Accounts` is the store that uses the hasher.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1051](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1051-a-local-account-belongs-to-one-local-connection-behind-a-named-pluggable-store-seam.md):
  a local account belongs to one local connection behind a named, pluggable store seam.
- [ADR-1238](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1238-a-password-is-hashed-and-verified-in-its-nfc-form-on-every-path.md):
  a password is hashed and verified in its NFC form on every path.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
