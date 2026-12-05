# NCode.Jose.Secrets.GoogleCloudKms

The opt-in Google Cloud Key Management Service remote key provider of the NCode.Jose key model. It holds signing and
encryption keys in the service, creates them there, signs, decrypts and agrees with them and destroys them. Credentials
come from Application Default Credentials, never from configuration.

## Registration

`builder.AddGoogleCloudKmsRemoteKeyProvider(configuration)` extends the `IServiceBuilder<SecretsLibrary>` that
`AddSecretsLibrary()` returns and binds the `SecretProtection:RemoteKeyProviders:GoogleCloudKms` section strictly,
validated when the host starts; `AddGoogleCloudKmsRemoteKeyProviderIfConfigured(configuration)` registers it only when
that section exists.

The service's client seam, `IGoogleCloudKmsClientFactory`, and the key name and checksum helpers,
`GoogleCloudKmsKeyName` and `GoogleCloudKmsChecksum`, are public.

## Related Packages

- `NCode.Jose.Secrets` resolves the remote keys this package holds.
- `NCode.Identity.Secrets.GoogleCloudKms` wraps a root key over this package's client.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [Remote keys](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/remote-keys.md)
- [Encryption at rest](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/encryption-at-rest.md)
- [ADR-1542](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1542-each-key-management-service-has-a-remote-key-provider-package-in-ncode-jose-and-a-key-wrapper-package-in-ncode-identity.md):
  each key management service has a remote-key provider package in NCode.Jose and a key-wrapper package in
  NCode.Identity.
- [ADR-1471](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1471-a-tenants-signing-and-encryption-keys-can-be-held-in-a-key-management-service.md):
  a tenant's signing and encryption keys can be held in a key management service.
- [ADR-1479](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1479-a-protocol-clients-and-a-bffs-keys-can-be-held-in-a-key-management-service.md):
  a protocol client's and a BFF's keys can be held in a key management service.
- [ADR-1478](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1478-a-background-job-destroys-the-key-management-service-keys-that-no-stored-secret-names.md):
  a background job destroys the key management service keys that no stored secret names.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
