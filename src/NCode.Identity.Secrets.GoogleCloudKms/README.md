# NCode.Identity.Secrets.GoogleCloudKms

The opt-in Google Cloud Key Management Service adapter of NCode.Identity's secrets: a key wrapper that wraps the master
keys of stored secrets with a root key that never leaves the service, and a remote key provider that holds the signing
and encryption keys of tenants, protocol clients and backends for frontend in the service, creates them there, and signs
and decrypts with them. Credentials come from Application Default Credentials, never from configuration.

## Registration

`builder.AddGoogleCloudKmsKeyWrapper(configuration)` extends the `IServiceBuilder<SecretPersistenceLibrary>` that
`AddPersistenceLibrary()` returns and binds the `SecretProtection:RootKeyProviders:GoogleCloudKms` section strictly. The
wrapper stays inert until `SecretProtection:RootKeyProvider` selects `google-cloud-kms`.

`builder.AddGoogleCloudKmsRemoteKeyProvider(configuration)` extends the `IServiceBuilder<SecretsLibrary>` that
`AddSecretsLibrary()` returns and binds the `SecretProtection:RemoteKeyProviders:GoogleCloudKms` section strictly,
validated when the host starts; `AddGoogleCloudKmsRemoteKeyProviderIfConfigured(configuration)` registers it only when
that section exists.

## Related Packages

- `NCode.Identity.Secrets.Persistence` holds the key hierarchy whose root key this package wraps.
- `NCode.Identity.Secrets` resolves the remote keys this package holds.
- `NCode.Identity.Secrets.AwsKms` and `NCode.Identity.Secrets.AzureKeyVault` are the adapters of the other key
  management services.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [Remote keys](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/remote-keys.md)
- [Encryption at rest](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/encryption-at-rest.md)
- [ADR-1260](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1260-a-key-wrapper-is-one-open-contract-and-each-key-management-service-has-one-adapter-package.md):
  a key wrapper is one open contract, and each key management service has one adapter package.
- [ADR-1471](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1471-a-tenants-signing-and-encryption-keys-can-be-held-in-a-key-management-service.md):
  a tenant's signing and encryption keys can be held in a key management service.
- [ADR-1479](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1479-a-protocol-clients-and-a-bffs-keys-can-be-held-in-a-key-management-service.md):
  a protocol client's and a BFF's keys can be held in a key management service.
- [ADR-1478](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1478-a-background-job-destroys-the-key-management-service-keys-that-no-stored-secret-names.md):
  a background job destroys the key management service keys that no stored secret names.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
