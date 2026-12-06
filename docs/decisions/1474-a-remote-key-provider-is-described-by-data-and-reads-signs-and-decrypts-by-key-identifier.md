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

- **A provider destroys the key it refuses.** Rejected: each of the three providers would carry its own copy of bounded,
  logged destruction, and a provider cancelled after creation would still lose the identifier.
- **An exception that carries the created identifier.** Rejected: each provider must remember to wrap every failure
  after creation, and a failure it misses leaves a key.
- **Retry only throttling on creation.** Rejected: the AWS and Azure SDKs cannot limit retry to throttling for one
  operation without replacing their pipeline.
- **One catalog for descriptors and providers.** Rejected: the consumers of data would construct providers.
- **A required location.** Rejected: a host that only reads keys has no location to give, and a value that only
  satisfies a validator can disagree with the keys.
- **An `Enabled` option.** Rejected: a second switch beside the location that can disagree with it, and a provider with
  a location and `Enabled` off is a state no consumer needs.
- **The provider reading the location.** Rejected: a provider that reads an option in its constructor breaks the
  rule that validation never constructs one, so its source reads the option and the descriptor carries the result.
- **The chosen design:** descriptors from sources, an optional location that sets `CreatesKeys`, one unretried
  creation, and signing into the caller's buffer.

## Consequences

- A throttled creation fails its seed or rollover pass, and the next pass creates the key.
- Azure creation costs one more read (`GetKey`), because creation and the public-key read are two phases.
- A key that the server created and could not keep is destroyed in one place, whichever provider created it.
- A signature written into the caller's buffer allocates no array for a non-DER row.
- A setting, a policy or a management request is validated, and the capabilities list the providers, without
  constructing a provider.
- A least-privilege identity binds a key a KMS already holds without `kms:CreateKey`.
- A provider that loses its location leaves the keys it created unswept.
- A `tenant_key_provider` that names a provider without a location is refused as an unregistered one.
- A BFF host registers the providers without a section.
- `GetPublicKeyAsync` reads the public half of any key a provider holds, which binding a key reads in place of a
  supplied public half
  ([ADR-1476](1476-the-management-api-creates-a-tenants-remote-key-and-binds-one-only-after-proving-it.md)).

## References

- [ADR-1471](1471-a-tenants-signing-and-encryption-keys-can-be-held-in-a-key-management-service.md)
- [ADR-1260](1260-a-key-wrapper-is-one-open-contract-and-each-key-management-service-has-a-key-wrapper-package.md)
- [ADR-1266](1266-binary-data-uses-bufferfactory-rentals-with-explicit-sensitivity-and-text-only-strict-encodings.md)
- [ADR-1478](1478-a-background-job-destroys-the-key-management-service-keys-that-no-stored-secret-names.md)
- [ADR-1479](1479-a-protocol-clients-and-a-bffs-keys-can-be-held-in-a-key-management-service.md)
- `NCode.Jose.Secrets.AwsKms`, `NCode.Jose.Secrets.AzureKeyVault`, `NCode.Jose.Secrets.GoogleCloudKms` (the providers)
