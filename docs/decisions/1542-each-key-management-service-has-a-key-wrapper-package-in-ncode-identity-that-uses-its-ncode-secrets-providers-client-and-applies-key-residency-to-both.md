# 1542. Each key management service has a key-wrapper package in NCode.Identity that uses its NCode.Secrets provider's client and applies key residency to both

- **Status:** Accepted
- **Date:** 2026-12-06
- **Deciders:** NCode Group

## Context

Each key management service's NCode.Identity package, `NCode.Identity.Secrets.AwsKms`, `.AzureKeyVault` or
`.GoogleCloudKms`
([ADR-1260](1260-a-key-wrapper-is-one-open-contract-and-each-key-management-service-has-a-key-wrapper-package.md)),
holds its key wrapper (`AwsKmsKeyWrapper`, …), which implements secrets management's `IKeyWrapper` over the root key
([ADR-1235](1235-stored-secrets-and-grant-payloads-are-protected-by-a-key-hierarchy-under-an-external-root-key.md)) and
is registered by `Add<Vendor>KeyWrapper()` on `IServiceBuilder<SecretPersistenceLibrary>`. The same service holds
tenants', protocol clients' and BFFs' remote keys
([ADR-1471](1471-a-tenants-signing-and-encryption-keys-can-be-held-in-a-key-management-service.md),
[ADR-1479](1479-a-protocol-clients-and-a-bffs-keys-can-be-held-in-a-key-management-service.md)) through the
NCode.Secrets product's remote-key provider package for that service, `NCode.Secrets.<Vendor>`, whose client factory
(`IAwsKmsClientFactory`, …) and key identifier parsers (`AwsKmsKeyArn`, …) are its public seam
([NCodeGroup/Secrets ADR-1569](https://github.com/NCodeGroup/Secrets/blob/v0.1.0/docs/decisions/1569-each-key-management-service-has-a-remote-key-provider-package-whose-client-is-its-public-seam.md)).
The key model and these provider packages are the NCode.Secrets product, which NCode.Jose builds on
([NCodeGroup/Jose ADR-1592](https://github.com/NCodeGroup/Jose/blob/v0.9.0/docs/decisions/1592-the-key-model-is-the-product-ncode-secrets-in-a-repository-of-its-own-and-a-keys-json-web-key-form-is-ncode-joses.md)).

The key wrapper also reaches an owner's key through an assumed identity: `KeyAccess` and `KeyAccessClientCache` are
secrets management's ([ADR-1414](1414-a-tenant-can-wrap-its-master-keys-under-a-root-key-it-controls.md)).

Both roles of the AWS and Google Cloud services take allowed regions, and the server sets the deployment's key
residency, `KeyResidencyOptions`, to its cell's cloud regions
([ADR-1500](1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)
decision 3).

No assembly reaches another's internals
([project-template ADR-0104](project-template/0104-no-cross-assembly-internalsvisibleto.md)).

## Decision

**Each key management service has a key-wrapper package in NCode.Identity, which keeps the adapter's name, references
the service's NCode.Secrets remote-key provider package for the service's client and applies the deployment's key
residency to both.**

1. **Key-wrapper packages.** `NCode.Identity.Secrets.AwsKms`, `.AzureKeyVault` and `.GoogleCloudKms` keep their names
   and hold the key wrapper, its options and `Add<Vendor>KeyWrapper()` on `IServiceBuilder<SecretPersistenceLibrary>`.
   Each references its provider package, a layered reference as a MIME mail transport's to `NCode.Identity.Mail.Mime` is
   (ADR-1500 decision 4), `NCode.Identity.Secrets.Abstractions` and `NCode.Identity.Secrets.Persistence.Abstractions`.
2. **Key residency stays in NCode.Identity.** The AWS and Google Cloud key-wrapper packages hold the post-configuration
   that applies `KeyResidencyOptions` to both roles' allowed regions, and `Add<Vendor>KeyWrapper()` registers it for
   both. The identity server's `AddConfiguration` registers every key wrapper, with no configuration gate, because a
   wrapper stays inert until the root or an owner selects it
   ([ADR-1260](1260-a-key-wrapper-is-one-open-contract-and-each-key-management-service-has-a-key-wrapper-package.md)
   decision 8), and each remote key provider whose configuration section exists. A host outside NCode.Identity limits a
   provider's regions through the provider's own `AllowedRegions`.

## Options considered

- **One adapter package per service in NCode.Secrets, key wrapper included.** Rejected: the key wrapper implements
  secrets management's `IKeyWrapper`, which stays in NCode.Identity, so NCode.Secrets would reference NCode.Identity.
- **Each role with its own copy of the client.** Rejected: two copies of the service's client, call settings and
  identifier rules drift.
- **The client in a third package per service.** Rejected: a package per service for one seam, which the provider
  already owns.
- **A key-wrapper package per service in NCode.Identity, over NCode.Secrets' provider package (chosen).**

## Consequences

- The identity server applies its cell's key residency to each key wrapper and remote key provider alike, and a host
  outside NCode.Identity sets a provider's regions itself.
- Smell: a key wrapper with its own copy of the service's client.

## References

- [ADR-1235](1235-stored-secrets-and-grant-payloads-are-protected-by-a-key-hierarchy-under-an-external-root-key.md) —
  the key hierarchy and the root key
- [ADR-1260](1260-a-key-wrapper-is-one-open-contract-and-each-key-management-service-has-a-key-wrapper-package.md) — the
  key wrapper contract and the adapter packages
- [ADR-1471](1471-a-tenants-signing-and-encryption-keys-can-be-held-in-a-key-management-service.md) — keys held in a key
  management service
- [NCodeGroup/Secrets ADR-1569](https://github.com/NCodeGroup/Secrets/blob/v0.1.0/docs/decisions/1569-each-key-management-service-has-a-remote-key-provider-package-whose-client-is-its-public-seam.md)
  — the remote-key provider packages
- [ADR-1478](1478-a-background-job-destroys-the-key-management-service-keys-that-no-stored-secret-names.md) — the
  destruction job
- [ADR-1479](1479-a-protocol-clients-and-a-bffs-keys-can-be-held-in-a-key-management-service.md) — a protocol client's
  and a BFF's keys held in a key management service
- [ADR-1500](1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)
  — the package naming rule
- [NCodeGroup/Jose ADR-1592](https://github.com/NCodeGroup/Jose/blob/v0.9.0/docs/decisions/1592-the-key-model-is-the-product-ncode-secrets-in-a-repository-of-its-own-and-a-keys-json-web-key-form-is-ncode-joses.md)
  — the key model and its providers are NCode.Secrets
- [ADR-1539](1539-secrets-management-is-ncode-identity-secrets-abstractions-over-the-ncode-secrets-key-model-and-neither-product-references-it.md)
  — secrets management over the key model
- [ADR-1541](1541-the-registration-builder-is-ncode-registration-a-standalone-package-in-a-repository-of-its-own.md) —
  the registration builder
- [project-template ADR-0104](project-template/0104-no-cross-assembly-internalsvisibleto.md) — no cross-assembly
  internals
- [`DefaultRegistration`](https://github.com/NCodeGroup/Secrets/blob/v0.1.0/src/NCode.Secrets.AwsKms/DefaultRegistration.cs)
  — the remote-key provider's registration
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
- [#1106](https://github.com/NCodeGroup/identity/issues/1106) (the provider packages from NCode.Secrets)
