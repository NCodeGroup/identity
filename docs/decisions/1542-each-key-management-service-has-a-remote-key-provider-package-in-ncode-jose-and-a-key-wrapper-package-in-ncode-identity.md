# 1542. Each key management service has a remote-key provider package in NCode.Jose and a key-wrapper package in NCode.Identity

- **Status:** Accepted
- **Date:** 2026-12-03
- **Deciders:** NCode Group

## Context

`NCode.Identity.Secrets.AwsKms`, `.AzureKeyVault` and `.GoogleCloudKms` each hold two roles over one service
([ADR-1260](1260-a-key-wrapper-is-one-open-contract-and-each-key-management-service-has-a-key-wrapper-package.md)). A
remote-key provider (`AwsKmsRemoteKeyProvider`, …) implements the key model's `IRemoteKeyProvider` for keys the service
holds ([ADR-1471](1471-a-tenants-signing-and-encryption-keys-can-be-held-in-a-key-management-service.md),
[ADR-1474](1474-a-remote-key-provider-is-described-by-data-and-reads-signs-and-decrypts-by-key-identifier.md),
[ADR-1478](1478-a-background-job-destroys-the-key-management-service-keys-that-no-stored-secret-names.md),
[ADR-1479](1479-a-protocol-clients-and-a-bffs-keys-can-be-held-in-a-key-management-service.md)), registered by
`Add<Vendor>RemoteKeyProvider()` and `Add<Vendor>RemoteKeyProviderIfConfigured()` on `IServiceBuilder<SecretsLibrary>`.
A key wrapper (`AwsKmsKeyWrapper`, …) implements secrets management's `IKeyWrapper` over the root key
([ADR-1235](1235-stored-secrets-and-grant-payloads-are-protected-by-a-key-hierarchy-under-an-external-root-key.md)),
registered by `Add<Vendor>KeyWrapper()` on `IServiceBuilder<SecretPersistenceLibrary>`, the one reason each adapter
references `NCode.Identity.Secrets.Persistence.Abstractions`.

Both roles share each adapter's client factory (`IAwsKmsClientFactory`, `IAzureKeyVaultClientFactory`,
`IGoogleCloudKmsClientFactory`) and key identifier parsers (`AwsKmsKeyArn`, `AzureKeyVaultKeyId`,
`GoogleCloudKmsKeyName`, `GoogleCloudKmsChecksum`). The client factories also take an access identity, which only the
key wrapper uses: `KeyAccess` and `KeyAccessClientCache` are secrets management, and the key wrapper reaches an owner's
key through an assumed identity
([ADR-1414](1414-a-tenant-can-wrap-its-master-keys-under-a-root-key-it-controls.md)).

The AWS and Google Cloud adapters post-configure both roles' allowed regions from `KeyResidencyOptions`, which the
server sets to its cell's cloud regions
([ADR-1500](1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)
decision 3).

No assembly reaches another's internals
([project-template ADR-0104](project-template/0104-no-cross-assembly-internalsvisibleto.md)).

## Decision

**Each service's adapter is two packages: the remote-key provider in NCode.Jose, named under the key model and
referencing only the product, and the key wrapper in NCode.Identity, which keeps the adapter's name, references the
provider's package for the service's client and applies the deployment's key residency to both.**

1. **Remote-key provider packages.** `NCode.Jose.Secrets.AwsKms`, `NCode.Jose.Secrets.AzureKeyVault` and
   `NCode.Jose.Secrets.GoogleCloudKms` hold the provider, its descriptors (`…RemoteKeyDescriptors`), its options and
   their validator, `SecretsLibraryRegistration` with `Add<Vendor>RemoteKeyProvider()` and
   `Add<Vendor>RemoteKeyProviderIfConfigured()`, and the service's SDK references; they reference the key model and the
   registration builder
   ([ADR-1541](1541-the-registration-builder-is-ncode-registration-a-standalone-package-in-a-repository-of-its-own.md))
   and no NCode.Identity project.
2. **The service's client is the provider package's public seam.** The service's client with the deployment's own
   credentials is public in the provider package: `IAwsKmsClientFactory`, `IAzureKeyVaultClientFactory`,
   `IGoogleCloudKmsClientFactory`, their `Default…` implementations, `AwsKmsClientConfiguration`,
   `AzureDirectoryClients` and the key identifier parsers. The clients that reach an owner's key through an access
   identity are the key-wrapper package's internal access-client factory, such as `IAwsKmsKeyAccessClientFactory`,
   which runs a call without an access through the provider's factory. Each registration registers the client
   factory with `TryAdd`.
3. **Key-wrapper packages.** `NCode.Identity.Secrets.AwsKms`, `.AzureKeyVault` and `.GoogleCloudKms` keep their names
   and hold the key wrapper, its options and `Add<Vendor>KeyWrapper()` on `IServiceBuilder<SecretPersistenceLibrary>`.
   Each references its provider package, a layered reference as a MIME mail transport's to `NCode.Identity.Mail.Mime` is
   (ADR-1500 decision 4), `NCode.Identity.Secrets.Abstractions` and `NCode.Identity.Secrets.Persistence.Abstractions`.
4. **Key residency stays in NCode.Identity.** The AWS and Google Cloud key-wrapper packages hold the post-configuration
   that applies `KeyResidencyOptions` to both roles' allowed regions, and `Add<Vendor>KeyWrapper()` registers it for
   both. The identity server's `AddConfiguration` registers every key wrapper, with no configuration gate, because a
   wrapper stays inert until the root or an owner selects it
   ([ADR-1260](1260-a-key-wrapper-is-one-open-contract-and-each-key-management-service-has-a-key-wrapper-package.md)
   decision 8), and each remote key provider whose configuration section exists. A host outside NCode.Identity limits a
   provider's regions through the provider's own `AllowedRegions`.
5. **Destruction.** The provider's `ListKeysAsync` and `DestroyKeyAsync` are the product's; the job that sweeps keys no
   stored secret names, and its stored-reference lookup, stay in `NCode.Identity.Secrets.Persistence` (ADR-1478).

## Options considered

- **One adapter package per service in the product, key wrapper included.** Rejected: the key wrapper implements secrets
  management's `IKeyWrapper`, which stays in NCode.Identity, so the product would reference NCode.Identity.
- **One adapter package per service in NCode.Identity.** Rejected: a KMS-held signing key is a key-model capability
  (`IRemoteSecretKey`), and a consumer that signs with one would take the identity server's persistence contracts.
- **Each role with its own copy of the client.** Rejected: two copies of the service's client, call settings and
  identifier rules drift.
- **The client in a third package per service.** Rejected: a package per service for one seam, which the provider
  already owns.
- **Two packages per service, the provider's in the product and the wrapper's in NCode.Identity over it (chosen).**

## Consequences

- A host that signs with KMS-held keys takes no key-wrapping code and no persistence contract.
- Smell: a provider package that references an NCode.Identity project or names `KeyAccess`, or a key wrapper with its
  own copy of the service's client.

## References

- [ADR-1235](1235-stored-secrets-and-grant-payloads-are-protected-by-a-key-hierarchy-under-an-external-root-key.md) —
  the key hierarchy and the root key
- [ADR-1260](1260-a-key-wrapper-is-one-open-contract-and-each-key-management-service-has-a-key-wrapper-package.md) — the
  key wrapper contract and the adapter packages
- [ADR-1471](1471-a-tenants-signing-and-encryption-keys-can-be-held-in-a-key-management-service.md) — keys held in a key
  management service
- [ADR-1474](1474-a-remote-key-provider-is-described-by-data-and-reads-signs-and-decrypts-by-key-identifier.md) — the
  remote-key provider
- [ADR-1478](1478-a-background-job-destroys-the-key-management-service-keys-that-no-stored-secret-names.md) — the
  destruction job
- [ADR-1479](1479-a-protocol-clients-and-a-bffs-keys-can-be-held-in-a-key-management-service.md) — a protocol client's
  and a BFF's keys held in a key management service
- [ADR-1500](1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)
  — the package naming rule
- [NCodeGroup/Jose ADR-1538](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1538-the-jose-stack-is-the-ncode-jose-product-and-its-packages-are-named-for-the-specifications-they-implement.md)
  — the product's package names
- [ADR-1539](1539-the-key-model-is-a-package-pair-of-ncode-jose-and-secrets-management-stays-in-ncode-identity-and-builds-on-it.md)
  — the key model
- [ADR-1541](1541-the-registration-builder-is-ncode-registration-a-standalone-package-in-a-repository-of-its-own.md) —
  the registration builder
- [project-template ADR-0104](project-template/0104-no-cross-assembly-internalsvisibleto.md) — no cross-assembly
  internals
- [`SecretsLibraryRegistration`](https://github.com/NCodeGroup/Jose/blob/v0.5.1/src/NCode.Jose.Secrets.AwsKms/SecretsLibraryRegistration.cs) — the remote-key
  provider's registration
- [`DefaultRegistration`](../../src/NCode.Identity.Secrets.AwsKms/DefaultRegistration.cs) — the key wrapper's
  registration
- [`IAwsKmsKeyAccessClientFactory`](../../src/NCode.Identity.Secrets.AwsKms/Facades/IAwsKmsKeyAccessClientFactory.cs)
  — the key wrapper's access-client factory
- [`KeyManagementServiceRegistration`](../../src/NCode.Identity.Server/SecretProtection/KeyManagementServiceRegistration.cs)
  — the identity server's registration of both roles
- [`AwsKmsKeyResidencyOptionsSetup`](../../src/NCode.Identity.Secrets.AwsKms/Options/AwsKmsKeyResidencyOptionsSetup.cs)
  — the key residency post-configuration
- [#1015](https://github.com/NCodeGroup/identity/issues/1015) (builds this decision)
- [#1012](https://github.com/NCodeGroup/identity/issues/1012) (this decision)
