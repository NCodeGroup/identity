# 1474. A remote key provider is described by data and reads, signs and decrypts by key identifier

- **Status:** Accepted
- **Date:** 2026-12-06
- **Deciders:** NCode Group

## Context

[ADR-1471](1471-a-tenants-signing-and-encryption-keys-can-be-held-in-a-key-management-service.md) holds a tenant's keys
in a key management service through vendor packages. This record defines the provider contract those packages
implement, and these forces shape it:

- **Validators reach providers.** The setting data source and `DefaultTenantKeyPolicy` ask which algorithms a provider
  holds, so code that only validates a setting would resolve providers, and a provider's constructor could read
  options, build a client or call the network.
- **A creation that is retried or fails after the service acted leaves a key.** An SDK that retries a key-creation call
  can create two keys, and a provider that creates a key and then fails a check (usage, spec, public key, size, curve)
  or is cancelled drops the identifier of a key it created. A key that no record names is never destroyed.
- **Exception types must tell a retry from a refusal.** A response that fails an integrity check is worth repeating; a
  key the provider refuses is not.
- **Signatures are returned as arrays.** Each signature would allocate an array that the caller then copies into its own
  buffer.
- **A hash does not belong in an abstractions type.** `NCode.Jose.Secrets.Abstractions` holds contracts and data.
- **A location serves creation only.** Each vendor has a key-creation location: `Region` for AWS KMS, `VaultUri` for
  Azure Key Vault and `KeyRing` for Google Cloud KMS. A provider uses it only to create and list keys; it reads, signs
  with, decrypts with and destroys a key where the key's own identifier names it. A BFF host only reads the keys its key
  rings name and proves them when it starts
  ([ADR-1479](1479-a-protocol-clients-and-a-bffs-keys-can-be-held-in-a-key-management-service.md)),
  so it has no location to name. A server whose identity lacks `kms:CreateKey` and `ListKeys` binds keys an operator
  created and never creates one. Every consumer that creates, lists or sweeps a provider's keys (the
  `tenant_key_provider` domain, the tenant key policy's start check, the secret generator, the sweep service and job,
  the management API's create) must know whether the provider can.

NCode.Jose decides how a remote key provider is described, creates, signs and decrypts, and the text form of
`RemoteKeyReference`
([NCodeGroup/Jose ADR-1568](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1568-a-remote-key-provider-is-described-by-data-and-reads-signs-and-decrypts-by-key-identifier.md),
decision 12 for the text form).

## Decision

**NCode.Identity names the group of each key it creates in a key management service under its own `ncid-` prefix, and
its hosts decide which providers they register.**

1. **The group name is computed in `NCode.Identity.Secrets.Persistence`.** `RemoteKeyGroupName.Create` (internal)
   computes the required `RemoteKeyCreationRequest.GroupName`: `ncid-`, a constant of NCode.Identity's own, plus the hex
   of 16 bytes of SHA-256 over the deployment, owner, provider, algorithm, spec, size and curve.
2. **The hosts register the providers.** The OP host registers a vendor only when its section exists, because the
   section is the operator's consent to reach that service with the deployment's identity. The console host registers
   every vendor unconditionally, because the provider does no I/O and reads each key where the key's identifier names
   it.

## Options considered

- **The product names the group.** Rejected: the `ncid-` prefix and the deployment and owner the name hashes are
  NCode.Identity's, and the product knows neither.
- **The OP host registers every vendor.** Rejected: the host would reach a service the operator never named with the
  deployment's identity, and a configuration section is that consent.
- **The console host registers only the vendors it has a section for.** Rejected: its providers do no I/O and read each
  key where the key's identifier names it, so a section would repeat what the identifier says.
- **The chosen design:** the group name computed in `NCode.Identity.Secrets.Persistence`, and each host registering the
  providers its role needs.

## Consequences

- Every key NCode.Identity creates in a key management service is named under `ncid-`, and one owner's successive keys
  for one algorithm and key specification are versions of one key there.
- Two deployments, or two owners, never share a group, because the name hashes both.
- An OP host reaches only the services its configuration names, and a console or BFF host registers the providers
  without a section.

## References

- [ADR-1471](1471-a-tenants-signing-and-encryption-keys-can-be-held-in-a-key-management-service.md)
- [ADR-1260](1260-a-key-wrapper-is-one-open-contract-and-each-key-management-service-has-a-key-wrapper-package.md)
- [ADR-1266](1266-binary-data-uses-bufferfactory-rentals-with-explicit-sensitivity-and-text-only-strict-encodings.md)
- [ADR-1478](1478-a-background-job-destroys-the-key-management-service-keys-that-no-stored-secret-names.md)
- [ADR-1479](1479-a-protocol-clients-and-a-bffs-keys-can-be-held-in-a-key-management-service.md)
- `NCode.Jose.Secrets.AwsKms`, `NCode.Jose.Secrets.AzureKeyVault`, `NCode.Jose.Secrets.GoogleCloudKms` (the providers)
