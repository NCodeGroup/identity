# 1474. NCode.Identity names each remote key's group under its own prefix, and each host registers the providers its role needs

- **Status:** Accepted
- **Date:** 2026-12-06
- **Deciders:** NCode Group

## Context

[ADR-1471](1471-a-tenants-signing-and-encryption-keys-can-be-held-in-a-key-management-service.md) holds a tenant's keys
in a key management service through the NCode.Secrets product's remote key providers, whose contract leaves two choices
to the host
([NCodeGroup/Secrets ADR-1568](https://github.com/NCodeGroup/Secrets/blob/v0.1.0/docs/decisions/1568-a-remote-key-provider-is-described-by-data-and-reads-signs-and-decrypts-by-key-identifier.md)).
These forces shape them:

- **The caller names a key's group.** A provider creates each key under the `RemoteKeyCreationRequest.GroupName` its
  caller computes, the stable key whose versions are one owner's successive keys for one algorithm and key specification
  ([NCodeGroup/Secrets ADR-1574](https://github.com/NCodeGroup/Secrets/blob/v0.1.0/docs/decisions/1574-a-remote-key-provider-names-the-keys-it-creates-under-a-prefix-the-host-configures.md)).
  Two deployments, or two owners, that share a service must never share a group.
- **A hash does not belong in an abstractions type.** `NCode.Secrets.Abstractions` holds contracts and data.
- **A configuration section is consent.** A registered provider reaches its service with the deployment's identity,
  which an operator grants by naming the service in configuration.
- **Reading a key needs no configuration.** A provider does no I/O when it is constructed, and it reads, signs with and
  decrypts with a key where the key's own identifier names it. The management console and a BFF host only read and prove
  the keys that stored secrets and key rings name
  ([ADR-1479](1479-a-protocol-clients-and-a-bffs-keys-can-be-held-in-a-key-management-service.md)).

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
- [ADR-1478](1478-a-background-job-destroys-the-key-management-service-keys-that-no-stored-secret-names.md)
- [ADR-1479](1479-a-protocol-clients-and-a-bffs-keys-can-be-held-in-a-key-management-service.md)
- [NCodeGroup/Secrets ADR-1568](https://github.com/NCodeGroup/Secrets/blob/v0.1.0/docs/decisions/1568-a-remote-key-provider-is-described-by-data-and-reads-signs-and-decrypts-by-key-identifier.md)
- [NCodeGroup/Secrets ADR-1574](https://github.com/NCodeGroup/Secrets/blob/v0.1.0/docs/decisions/1574-a-remote-key-provider-names-the-keys-it-creates-under-a-prefix-the-host-configures.md)
- `NCode.Secrets.AwsKms`, `NCode.Secrets.AzureKeyVault`, `NCode.Secrets.GoogleCloudKms` (the providers)
