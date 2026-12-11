# 1539. Secrets management is NCode.Identity.Secrets.Abstractions over the NCode.Secrets key model, and neither product references it

- **Status:** Accepted
- **Date:** 2026-12-06
- **Deciders:** NCode Group

## Context

`NCode.Identity.Secrets.Abstractions` holds secrets management: `KeyWrapping/` with `IKeyWrapper`, `Verifiers/` with the
client-secret verifiers, and `Options/KeyResidencyOptions`. `NCode.Identity.Secrets.Persistence` and the KMS key
wrappers implement it. It references the key model of the NCode.Secrets product, the package pair
`NCode.Secrets.Abstractions` and `NCode.Secrets`, which NCodeGroup/Secrets publishes, and the NCode.Jose product builds
a key's JSON Web Key form on that key model
([NCodeGroup/Jose ADR-1592](https://github.com/NCodeGroup/Jose/blob/v0.9.0/docs/decisions/1592-the-key-model-is-the-product-ncode-secrets-in-a-repository-of-its-own-and-a-keys-json-web-key-form-is-ncode-joses.md)).

The forces:

- Key types are one open catalog of registered descriptors, each a key type's seam
  ([NCodeGroup/Secrets ADR-1560](https://github.com/NCodeGroup/Secrets/blob/v0.1.0/docs/decisions/1560-a-key-type-is-one-registered-descriptor-in-one-catalog-and-stored-key-material-is-decoded-by-its-encoding.md)).
- Stored secrets sit under a root key a key wrapper holds
  ([ADR-1235](1235-stored-secrets-and-grant-payloads-are-protected-by-a-key-hierarchy-under-an-external-root-key.md)).
- A client secret is a one-way verifier
  ([ADR-1391](1391-a-client-secret-is-a-one-way-verifier-unless-its-method-keys-from-its-utf-8-octets.md)).

## Decision

**Secrets management is `NCode.Identity.Secrets.Abstractions`, which stays in NCode.Identity and references the
NCode.Secrets key model, and no package of NCode.Secrets or NCode.Jose references it.**

1. **Secrets management.** `NCode.Identity.Secrets.Abstractions` keeps `KeyWrapping/`, `Verifiers/` and
   `Options/KeyResidencyOptions` in the namespaces `NCode.Identity.Secrets.KeyWrapping`, `.Verifiers` and `.Options`,
   and references `NCode.Secrets.Abstractions`. Its implementations stay in `NCode.Identity.Secrets.Persistence` and
   the KMS key wrappers: a contracts package whose implementation is named for its technology, as
   `NCode.Identity.OpenId.Persistence.Abstractions` is
   ([ADR-1500](1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)
   decision 2).
2. **Direction.** Secrets management, persistence, OpenID and the server reference the key model; the key model
   references no NCode.Identity or NCode.Jose package, and a Jose, Jwt, Cose or Cwt package references the key model
   alone.
3. **What holds.** Key types stay one open catalog of registered descriptors, each a key type's seam
   ([NCodeGroup/Secrets ADR-1560](https://github.com/NCodeGroup/Secrets/blob/v0.1.0/docs/decisions/1560-a-key-type-is-one-registered-descriptor-in-one-catalog-and-stored-key-material-is-decoded-by-its-encoding.md)),
   a key's JSON Web Key form stays NCode.Jose's, the root-key hierarchy stays secrets management's (ADR-1235), and
   client secrets stay one-way verifiers (ADR-1391).

## Options considered

- **All of `NCode.Identity.Secrets.Abstractions` in NCode.Secrets.** Rejected: wrapping under the root key,
  client-secret verifiers and the deployment's key residency are the identity server's.
- **Secrets management in NCode.Identity, over the NCode.Secrets key model (chosen).**

## Consequences

- A change to key wrapping, the client-secret verifiers or key residency is a change to NCode.Identity alone, and no
  release of NCode.Secrets or NCode.Jose carries it.
- Smell: a package of NCode.Secrets or NCode.Jose that references `NCode.Identity.Secrets.Abstractions`.

## References

- [ADR-1235](1235-stored-secrets-and-grant-payloads-are-protected-by-a-key-hierarchy-under-an-external-root-key.md) —
  the root-key hierarchy
- [ADR-1391](1391-a-client-secret-is-a-one-way-verifier-unless-its-method-keys-from-its-utf-8-octets.md) — the
  client-secret verifier
- [ADR-1500](1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)
  — the one-capability pair
- [NCodeGroup/Jose ADR-1592](https://github.com/NCodeGroup/Jose/blob/v0.9.0/docs/decisions/1592-the-key-model-is-the-product-ncode-secrets-in-a-repository-of-its-own-and-a-keys-json-web-key-form-is-ncode-joses.md)
  — the key model is NCode.Secrets, and a key's JSON Web Key form is NCode.Jose's
- [NCodeGroup/Secrets ADR-1560](https://github.com/NCodeGroup/Secrets/blob/v0.1.0/docs/decisions/1560-a-key-type-is-one-registered-descriptor-in-one-catalog-and-stored-key-material-is-decoded-by-its-encoding.md)
  — the key-type catalog and its descriptors
- [`IKeyWrapper`](../../src/NCode.Identity.Secrets.Abstractions/KeyWrapping/IKeyWrapper.cs) — secrets management's key
  wrapper
- [#1013](https://github.com/NCodeGroup/identity/issues/1013) (the split)
- [#1106](https://github.com/NCodeGroup/identity/issues/1106) (the key model from NCode.Secrets)
