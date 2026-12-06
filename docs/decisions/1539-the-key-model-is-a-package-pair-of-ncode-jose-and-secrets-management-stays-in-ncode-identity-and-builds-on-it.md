# 1539. The key model is a package pair of NCode.Jose, and secrets management stays in NCode.Identity and builds on it

- **Status:** Accepted
- **Date:** 2026-12-03
- **Deciders:** NCode Group

## Context

`NCode.Identity.Secrets.Abstractions` holds two capabilities: the key model (`Keys/` with `SecretKey` and
`IRemoteSecretKey`, `KeyTypes/`, `KeyMaterial/`, `Collections/`, `RemoteKeys/`, and the root `SecretEncodings`,
`SecretKeyTypes`, `SecretKeyUses` and `SecretsLibrary`) and secrets management (`KeyWrapping/` with `IKeyWrapper`,
`Verifiers/` with the client-secret verifiers, and `Options/KeyResidencyOptions`). No key-model type names a
secrets-management type, and the Jose, Jwt, Cose and Cwt projects use only key-model namespaces.

`NCode.Identity.Secrets` implements only the key model, registered by `AddSecretsLibrary()`; key wrapping and verifiers
are implemented in `NCode.Identity.Secrets.Persistence` and the KMS adapters.

A KMS-held key signs, decrypts and agrees through `IRemoteKeyResolver` and `IRemoteKeyProvider`, one contract that also
creates, lists, retags and destroys a key
([ADR-1474](1474-a-remote-key-provider-is-described-by-data-and-reads-signs-and-decrypts-by-key-identifier.md)) and
whose members take every type of `RemoteKeys/`.

The forces:

- Key types are one open catalog of registered descriptors
  ([ADR-1067](1067-secret-key-types-form-one-catalog-and-authenticated-management-callers-discover-the-deployments-capabilities.md)).
- The descriptor is a key type's seam, and persistence only persists
  ([ADR-1104](1104-a-key-type-is-one-registered-descriptor-and-public-keys-are-imported-and-stored-by-encoding.md)).
- Stored secrets sit under a root key a key wrapper holds
  ([ADR-1235](1235-stored-secrets-and-grant-payloads-are-protected-by-a-key-hierarchy-under-an-external-root-key.md)).
- A client secret is a one-way verifier
  ([ADR-1391](1391-a-client-secret-is-a-one-way-verifier-unless-its-method-keys-from-its-utf-8-octets.md)).

## Decision

**The key model is the pair `NCode.Jose.Secrets.Abstractions` and `NCode.Jose.Secrets` of the product. Secrets
management is `NCode.Identity.Secrets.Abstractions`, which stays in NCode.Identity and references the key model, and no
package of the product references it.**

1. **The key model's contracts.** `NCode.Jose.Secrets.Abstractions` holds `Keys/`, `KeyTypes/`, `KeyMaterial/`,
   `Collections/`, all of `RemoteKeys/`, and `SecretEncodings`, `SecretKeyTypes`, `SecretKeyUses` and `SecretsLibrary`.
   All of `RemoteKeys/`, because a remote key signs through `IRemoteKeyProvider`, one contract whose members take every
   type of the folder, and a KMS-held key's provider is a package of the product.
2. **The key model's implementation.** `NCode.Jose.Secrets` is the whole of `NCode.Identity.Secrets`, which holds no
   secrets management; `AddSecretsLibrary()` returns `IServiceBuilder<SecretsLibrary>`. No `NCode.Identity.Secrets`
   project remains.
3. **Secrets management.** `NCode.Identity.Secrets.Abstractions` keeps `KeyWrapping/`, `Verifiers/` and
   `Options/KeyResidencyOptions` in the namespaces `NCode.Identity.Secrets.KeyWrapping`, `.Verifiers` and `.Options`,
   and references `NCode.Jose.Secrets.Abstractions`. Its implementations stay in `NCode.Identity.Secrets.Persistence`
   and the KMS key wrappers: a contracts package whose implementation is named for its technology, as
   `NCode.Identity.OpenId.Persistence.Abstractions` is
   ([ADR-1500](1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)
   decision 2).
4. **Direction.** Secrets management, persistence, OpenID and the server reference the key model; the key model
   references no NCode.Identity project, and a Jose, Jwt, Cose or Cwt project references the key model alone.
5. **What holds.** Key types stay one open catalog of registered descriptors (ADR-1067 decision 3), the descriptor stays
   a key type's seam (ADR-1104), the root-key hierarchy stays secrets management's (ADR-1235), and client secrets stay
   one-way verifiers (ADR-1391).

## Options considered

- **Only the remote-key contracts `IRemoteSecretKey` names (`RemoteKeyBinding`) in the key model.** Rejected: a remote
  key signs through `IRemoteKeyProvider`, and a provider without its creation, listing and destruction members is a
  second contract for one service.
- **`IRemoteKeyProvider` split into operating and lifecycle contracts.** Rejected: ADR-1474 makes it one contract
  described by data; a provider that creates no keys says so in its descriptor.
- **All of `NCode.Identity.Secrets.Abstractions` in the product.** Rejected: wrapping under the root key, client-secret
  verifiers and the deployment's key residency are the identity server's.
- **A key-model pair in the product, and secrets management over it in NCode.Identity (chosen).**

## Consequences

- [#1013](https://github.com/NCodeGroup/identity/issues/1013) builds the split under these names, and edits the records
  and readmes that name the packages it splits, ADR-1067,
  [NCodeGroup/Jose ADR-1068](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1068-elliptic-curves-are-one-extensible-catalog-and-an-imported-point-is-checked-against-its-curve.md),
  ADR-1104 and ADR-1500 among them.
- Smell: a Jose, Jwt, Cose or Cwt project that references `NCode.Identity.Secrets.Abstractions`, or a key-model type
  that names a key wrapper, verifier or residency.

## References

- [ADR-1067](1067-secret-key-types-form-one-catalog-and-authenticated-management-callers-discover-the-deployments-capabilities.md)
  — the open catalog of key types
- [ADR-1104](1104-a-key-type-is-one-registered-descriptor-and-public-keys-are-imported-and-stored-by-encoding.md) — the
  descriptor as a key type's seam
- [ADR-1235](1235-stored-secrets-and-grant-payloads-are-protected-by-a-key-hierarchy-under-an-external-root-key.md) —
  the root-key hierarchy
- [ADR-1391](1391-a-client-secret-is-a-one-way-verifier-unless-its-method-keys-from-its-utf-8-octets.md) — the
  client-secret verifier
- [ADR-1474](1474-a-remote-key-provider-is-described-by-data-and-reads-signs-and-decrypts-by-key-identifier.md) — the
  remote-key provider
- [ADR-1500](1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)
  — the one-capability pair
- [NCodeGroup/Jose ADR-1538](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1538-the-jose-stack-is-the-ncode-jose-product-and-its-packages-are-named-for-the-specifications-they-implement.md)
  — the product's package names
- [`IRemoteSecretKey`](https://github.com/NCodeGroup/Jose/blob/v0.5.1/src/NCode.Jose.Secrets.Abstractions/Keys/IRemoteSecretKey.cs) — a key held remotely
- [`IRemoteKeyProvider`](https://github.com/NCodeGroup/Jose/blob/v0.5.1/src/NCode.Jose.Secrets.Abstractions/RemoteKeys/IRemoteKeyProvider.cs) — the one
  remote-key contract
- [`IKeyWrapper`](../../src/NCode.Identity.Secrets.Abstractions/KeyWrapping/IKeyWrapper.cs) — secrets management's key
  wrapper
- [`DefaultRegistration`](https://github.com/NCodeGroup/Jose/blob/v0.5.1/src/NCode.Jose.Secrets/DefaultRegistration.cs) — the key model's registration
- [#1013](https://github.com/NCodeGroup/identity/issues/1013) (the split)
