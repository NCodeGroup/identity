# NCode.Identity.Secrets.GoogleCloudKms

The opt-in Google Cloud Key Management Service key wrapper of NCode.Identity's secrets: it wraps the master keys of
stored secrets with a root key that never leaves the service, and reaches an owner's root key by impersonating the
service account the owner names
([ADR-1414](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1414-a-tenant-can-wrap-its-master-keys-under-a-root-key-it-controls.md)).
Credentials come from Application Default Credentials, never from configuration.

## Registration

`builder.AddGoogleCloudKmsKeyWrapper(configuration)` extends the `IServiceBuilder<SecretPersistenceLibrary>` that
`AddPersistenceLibrary()` returns and binds the `SecretProtection:RootKeyProviders:GoogleCloudKms` section strictly. The
wrapper stays inert until `SecretProtection:RootKeyProvider` selects `google-cloud-kms`. It also applies the
deployment's key residency to `GoogleCloudKmsRemoteKeyProviderOptions`. The identity server's `AddConfiguration`
registers it.

## Related Packages

- `NCode.Identity.Secrets.Persistence` holds the key hierarchy whose root key this package wraps.
- `NCode.Jose.Secrets.GoogleCloudKms` is the remote key provider and the service's client this package builds on.
- `NCode.Identity.Secrets.AwsKms` and `NCode.Identity.Secrets.AzureKeyVault` are the adapters of the other key
  management services.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [Remote keys](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/remote-keys.md)
- [Encryption at rest](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/encryption-at-rest.md)
- [ADR-1260](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1260-a-key-wrapper-is-one-open-contract-and-each-key-management-service-has-a-key-wrapper-package.md):
  a key wrapper is one open contract, and each key management service has a key-wrapper package.
- [ADR-1542](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1542-each-key-management-service-has-a-key-wrapper-package-in-ncode-identity-that-uses-its-ncode-secrets-providers-client-and-applies-key-residency-to-both.md)
- [ADR-1471](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1471-a-tenants-signing-and-encryption-keys-can-be-held-in-a-key-management-service.md):
  a tenant's signing and encryption keys can be held in a key management service.
- [ADR-1479](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1479-a-protocol-clients-and-a-bffs-keys-can-be-held-in-a-key-management-service.md):
  a protocol client's and a BFF's keys can be held in a key management service.
- [ADR-1478](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1478-a-background-job-destroys-the-key-management-service-keys-that-no-stored-secret-names.md):
  a background job destroys the key management service keys that no stored secret names.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
