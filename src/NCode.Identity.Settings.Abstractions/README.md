# NCode.Identity.Settings.Abstractions

The contracts of NCode.Identity's settings: setting descriptors (`SettingDescriptor`), scopes
(`SettingScopeDescriptor`), rules and merges (`SettingRules`, `SettingMerge`), setting collections with their providers
and factories, the setting serializer, and the `SettingsLibrary` marker.

## Registration

The package holds contracts only and registers nothing: `AddSettingsLibrary()` from `NCode.Identity.Settings` registers
their implementations.

## Related Packages

- `NCode.Identity.Settings` is the implementation.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1010](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1010-settings-merge-as-ceilings-and-floors-unset-lists-restrict-nothing-and-a-secure-baseline-supplies-defaults.md):
  settings merge as ceilings and floors, and a secure baseline supplies defaults.
- [ADR-1150](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1150-vocabularies-are-open-unless-provably-closed.md):
  vocabularies are open unless provably closed.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
