# 1479. A protocol client's and a BFF's keys can be held in a key management service

- **Status:** Accepted
- **Date:** 2026-11-08
- **Deciders:** NCode Group

## Context

A protocol client's key ring is a keyed `ISecretKeyCollectionProvider`
([ADR-1285](1285-the-protocol-client-is-a-framework-free-library-over-the-familys-jose-stack-and-named-key-rings.md)), and the
protocol client loads named key rings from a configuration section, from PEM files
([ADR-1439](1439-a-bff-loads-its-configured-key-rings-at-start-and-refuses-frontends-naming-an-unknown-ring.md)). Without a key management
service (KMS), the private halves of the client-assertion, DPoP and decryption keys live in the memory of every
replica.

A KMS can hold a tenant's signing and encryption keys, and the key's row kind gives each its use
([ADR-1471](1471-a-tenants-signing-and-encryption-keys-can-be-held-in-a-key-management-service.md),
[NCodeGroup/Jose ADR-1575](https://github.com/NCodeGroup/Jose/blob/v0.5.1/docs/decisions/1575-a-remote-key-is-an-rsa-or-ecc-key-that-holds-its-public-half-acts-only-as-its-rows-kind-and-has-every-result-checked-locally.md)).
The secret generator reads a bound key's public half and the management API proves that the key signs or decrypts
([ADR-1476](1476-the-management-api-creates-a-tenants-remote-key-and-binds-one-only-after-proving-it.md)). Each of those
reads and proves a key in its own code.

A keyed provider is resolved synchronously, so a key that is read from a KMS when the provider is first resolved blocks
on I/O and surfaces a broken key at the first login. The orphaned-key sweep destroys only keys that carry its
deployment's tag
([ADR-1478](1478-a-background-job-destroys-the-key-management-service-keys-that-no-stored-secret-names.md)).

## Decision

**A key ring entry can name a key that a KMS holds. One resolver reads such a key for the secret generator, the
serializer and every key ring, one prover proves it for the management API and the protocol client, and the protocol
client reads and proves every configured key ring when the host starts.**

1. **One resolver.** `IRemoteKeyResolver` (`NCode.Jose.Secrets.Abstractions`, namespace `NCode.Jose.Secrets.RemoteKeys`;
   `DefaultRemoteKeyResolver` in `NCode.Jose.Secrets`, registered by `AddSecretsLibrary`) has three members:
   - `RemoteKeyResolution Resolve(RemoteKeyAlgorithmSelector selector)` finds, without a KMS call, a secret type whose
     descriptor is an `IRemoteSecretKeyTypeDescriptor`, the registered provider and its row of any kind. The public
     `RemoteKeyResolution { Provider, Algorithm }` has `RemoteKeyBinding Bind(string keyId)`.
   - `ValueTask<SecretKey> ReadKeyAsync(RemoteKeyBinding binding, KeyMetadata metadata, CancellationToken)` reads the
     `SubjectPublicKeyInfo` with `GetPublicKeyAsync` and calls `CreateKey`.
   - `SecretKey CreateKey(RemoteKeyBinding binding, KeyMetadata metadata, ReadOnlySpan<byte> subjectPublicKeyInfo)`
     creates the `IRemoteSecretKey` through the descriptor's `CreateRemoteKey` and sets `Use` and `Algorithm` from the
     row: `metadata with { Use = binding.Algorithm.Use, Algorithm = binding.Algorithm.Algorithm }`.

   The secret generator's create and bind, the serializer's stored remote secrets, every configured key ring and a host that
   composes a client key ring in code use the resolver, so one path resolves and reads a remote key.
2. **One refusal signal.** `RemoteKeyRefusedException` (sealed, `Exception`, `NCode.Jose.Secrets.Abstractions`,
   namespace `NCode.Jose.Secrets.RemoteKeys`) is what the resolver, the generator and the prover throw for a refused
   request, for example `The remote key provider '{provider}' is not registered.` A provider's documented
   `ArgumentException`, `CryptographicException` and `IOException` from `GetPublicKeyAsync` propagate unwrapped. The
   management API's `400` mapping catches `RemoteKeyRefusedException`. The serializer wraps a refusal in its
   `InvalidOperationException` as `The secret '{secretId}' cannot be read as a remote key: {refusal message}`.
3. **One proof.** `IRemoteKeyProver` (`NCode.Jose.Abstractions`, namespace `NCode.Jose`; `DefaultRemoteKeyProver` in
   `NCode.Jose`, registered by `AddJoseLibrary`) has `ValueTask ProveAsync(SecretKey secretKey, CancellationToken)`. The
   key must be an `IRemoteSecretKey` (`ArgumentException` otherwise), and its row's `alg` selects the proof:
   - A `SignatureAlgorithm` signs 32 random bytes through the KMS, and `SignAsync` verifies the signature with the
     key's public half.
   - A `KeyManagementAlgorithm` decrypts 32 random bytes that are encrypted to the half as a compact JWE (`A256GCM`).

   A failed proof (`JoseException`, `CryptographicException` or a payload that differs) and an `alg` that is no
   registered signature or key-management algorithm throw `RemoteKeyRefusedException`; any other exception
   propagates. The management importer and the protocol client's key rings use the prover, so the proof logic exists once.
4. **Remote key providers register on the secrets library.** `Add<Vendor>RemoteKeyProvider` and
   `Add<Vendor>RemoteKeyProviderIfConfigured` extend `IServiceBuilder<SecretsLibrary>`, because the port and its
   catalogs are secrets-library services and a BFF or a protocol client composes no persistence library. The key wrappers stay on
   `IServiceBuilder<SecretPersistenceLibrary>`. The section is `SecretProtection:RemoteKeyProviders:<Vendor>` in every
   host, so one provider has one section; no `Bff:` child section is used, because `Bff` binds strictly and the child
   would give one provider two names. The OP host registers a vendor on `identityServer.SecretsLibraryBuilder`
   only when its section exists, and the management console's host registers every vendor on
   `managementConsole.IdentityBffBuilder.SecretsLibraryBuilder` without a key-creation location, so it creates no key.
5. **The protocol client uses a remote key as it uses a local one.** `PrivateKeyJwtClientAuthenticator` and `DefaultDPoPProofService`
   sign through `SignatureAlgorithm.SignAsync`, the provider-JWT validator decrypts through the asynchronous JWE path,
   and the credential selector matches a key's metadata `Use` and `Algorithm`, which the row sets. A host that
   composes the client in code reads each key with `IRemoteKeyResolver` and proves it with `IRemoteKeyProver` before
   its key ring is first resolved.
6. **Key ring entries.** `KeyRings:{name}:RemoteKeys:{kid}`, in the top-level `KeyRings` section that
   `AddOpenIdClientKeyRings` binds, binds
   `ClientRemoteKeyOptions { Provider, KeyId, Algorithm, SecretType, KeySizeBits, Curve }`. The entry's name is the
   `kid`, as a PEM file's name is. Every selector field is explicit, because an RSA algorithm fits several sizes. A key
   ring lists PEM files, remote keys or both, at least one key, and no two ids equal without case. The options validator
   fails startup with one message per problem: an empty ring, a duplicate id, a key without an id, an id that is not
   letters and digits in groups separated by single `.`, `_` or `-` of at most 64 characters, a malformed provider name
   (lowercase letters and digits in groups separated by single hyphens), a blank `KeyId`, `Algorithm` or `SecretType`,
   and a non-positive `KeySizeBits`. Whether the provider is registered and has the row is checked when the ring loads
   (rule 7).

   The row decides each remote key's use, so one client-authentication ring holds a signing key and a decryption key
   side by side, and `/bff/jwks` publishes both halves with their `use`.
7. **A remote key is resolved, read and proved as its ring loads, and a failure stops the host.** The ring loads as
   [ADR-1439](1439-a-bff-loads-its-configured-key-rings-at-start-and-refuses-frontends-naming-an-unknown-ring.md) describes.
   A remote key is resolved, read and proved before its ring loads, so a key that the deployment's identity cannot
   read or use stops the host with `The key ring '{ring}' cannot load the remote key '{kid}' from the remote
   key provider '{provider}': {reason}`, with the cause as the inner exception. A ring's keyed provider resolves once
   `StartingAsync` has run: a service that resolves it earlier, such as an eager
   singleton or an options validator, gets an `InvalidOperationException` that names the ring. The BFF resolves a ring
   only when a request uses it, and the set check of
   [ADR-1439](1439-a-bff-loads-its-configured-key-rings-at-start-and-refuses-frontends-naming-an-unknown-ring.md) asks only whether the ring is
   registered (`IClientKeyRingProvider.HasKeyRing`), so nothing resolves a ring before it loads.
8. **A ring's KMS key is the operator's.** Neither a BFF nor the protocol client creates, tags or destroys a KMS key, so
   neither needs `SecretProtection:RemoteKeys:Deployment`, and no stored secret names a key ring's key: it is not a
   reference that `IRemoteKeyReferenceStore` reads. The sweep lists only keys whose group name begins `ncid-` and that
   carry its deployment's tag
   ([ADR-1478](1478-a-background-job-destroys-the-key-management-service-keys-that-no-stored-secret-names.md),
   [NCodeGroup/Jose ADR-1577](https://github.com/NCodeGroup/Jose/blob/v0.5.1/docs/decisions/1577-a-remote-key-provider-lists-only-its-configured-locations-keys-retags-a-key-by-its-identifier-and-destroys-keys-recoverably.md)),
   so a ring's key is never swept unless the operator gives it both. The operator gives it neither.
9. **DPoP keys can be KMS-held by the same entries.** The vocabulary is not closed by use. Every DPoP proof, each
   token request and each forwarded call with a DPoP-bound token, is a KMS signature (a round trip, a fee and the
   service's quota), whereas a client-authentication key signs once per token request. An operator holds the
   client-authentication key and the decryption key in the KMS, and keeps the DPoP key local unless the threat model
   needs it and the request rate fits the quota. A per-session ephemeral DPoP key never goes to a KMS.
10. **Permissions for a ring's remote key.** AWS needs `kms:GetPublicKey` plus `kms:Sign`, `kms:Decrypt` or
    `kms:DeriveSharedSecret` as the row says. Azure needs `Key Vault Crypto User` on the key. Google needs
    `cloudkms.cryptoKeyVersions.viewPublicKey` plus `.useToSign` or `.useToDecrypt`.

## Options considered

- **The public half in configuration.** Rejected: the operator exports and pastes it, and a mismatch shows only at the
  first use.
- **Lazy loading on first use.** Rejected: it blocks on I/O, and a broken key surfaces at the first login.
- **Key ring entries inside the `Bff` section.** Rejected: key rings are the protocol client's, so a host that composes
  a client without a BFF configures the same entries.
- **A `Bff:RemoteKeyProviders` section.** Rejected: it gives one provider two names (rule 4).
- **No start-time proof.** Rejected: a missing sign or decrypt permission surfaces only at the first login.
- **Key ring keys restricted to signing.** Rejected: the row decides the use, and the client decrypts with its ring.
- **Recording key ring keys for the sweep.** Rejected: the protocol client has no secret store, and the keys are the operator's.
- **Chosen: one resolver, one prover and a start-time read and proof of every ring.** A broken key stops the host
  before it serves a login, and the generator, the management API and the protocol client share one path.

## Consequences

- A replica needs its KMS reachable to start.
- Each start costs one public-key read and one proof per remote key.
- Each token request with a remote client key costs one KMS signature, each DPoP proof with a remote DPoP key another,
  and each encrypted token a KMS decryption or agreement.
- The JWKS needs no KMS call.
- A key ring change takes effect on restart.
- An operator keeps key ring keys out of the `ncid-` groups and the deployment's tag.

## References

- [ADR-1285](1285-the-protocol-client-is-a-framework-free-library-over-the-familys-jose-stack-and-named-key-rings.md)
- [ADR-1286](1286-the-protocol-client-binds-tokens-with-dpop-whenever-the-provider-supports-it.md)
- [ADR-1439](1439-a-bff-loads-its-configured-key-rings-at-start-and-refuses-frontends-naming-an-unknown-ring.md)
- [ADR-1442](1442-a-bff-serves-the-frontends-its-configuration-lists-each-selected-per-request-by-an-open-rule.md)
- [ADR-1471](1471-a-tenants-signing-and-encryption-keys-can-be-held-in-a-key-management-service.md)
- [NCodeGroup/Jose ADR-1565](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1565-signing-and-content-key-unwrapping-are-asynchronous-from-the-jose-algorithm-to-every-caller.md)
- [NCodeGroup/Jose ADR-1568](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1568-a-remote-key-provider-is-described-by-data-and-reads-signs-and-decrypts-by-key-identifier.md)
- [ADR-1476](1476-the-management-api-creates-a-tenants-remote-key-and-binds-one-only-after-proving-it.md)
- [ADR-1478](1478-a-background-job-destroys-the-key-management-service-keys-that-no-stored-secret-names.md)
- RFC 7523 §2.2
- RFC 9449
