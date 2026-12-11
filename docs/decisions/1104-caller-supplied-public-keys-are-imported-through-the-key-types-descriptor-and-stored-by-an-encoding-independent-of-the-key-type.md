# 1104. Caller-supplied public keys are imported through the key type's descriptor and stored by an encoding independent of the key type

- **Status:** Accepted
- **Date:** 2026-12-06
- **Deciders:** NCode Group

## Context

A secret key type has several operations: it is generated, imported, deserialized from storage, and exported as a JSON
Web Key and a SubjectPublicKeyInfo (SPKI) PEM. The persistence services generate, import and store keys of every type a
host registers, so a persistence service that switches on the key type touches a seam for every new type, and a type it
does not know persists but does not round-trip.

A relying party's key cannot be onboarded if the server only generates keys. `private_key_jwt` (OpenID Connect Core
section 9), JWT-Secured Authorization Requests (JAR) and `self_signed_tls_client_auth`
([RFC 8705](https://www.rfc-editor.org/rfc/rfc8705) section 2.2) need the client to generate its own key pair and
register only the public half, as a JWK, a PEM or a certificate. A server-generated secret is revealed once and never
cached ([ADR-1050](1050-a-secret-is-generated-by-the-server-revealed-once-and-never-cached.md)), so caller-supplied
material needs its own path.

The persisted form has two independent facts. The crypto family (`symmetric`, `rsa`, `ecc`, `okp`, `akp`) says what the
key is. The stored container says how the bytes decode: a PKCS#8 private key, an SPKI public key or an X.509
certificate. One discriminator cannot express both, and a certificate is a container of an `rsa` or `ecc` key, not a
key type of its own.

NCode.Secrets decides that a key type is one registered descriptor in one catalog and that stored key material is
decoded by its encoding
([NCodeGroup/Secrets ADR-1560](https://github.com/NCodeGroup/Secrets/blob/v0.1.0/docs/decisions/1560-a-key-type-is-one-registered-descriptor-in-one-catalog-and-stored-key-material-is-decoded-by-its-encoding.md)).

## Decision

**Caller-supplied public keys are imported through the key type's registered descriptor and stored by an encoding that
is independent of the key type.**

1. **The persistence services only persist.** `DefaultSecretGenerator`, `DefaultSecretImporter` and
   `DefaultSecretSerializer` resolve the descriptor by `SecretType` and delegate to it. They keep the persistence
   concerns: protecting generated private and symmetric material under the owner's master key, storing imported public
   material unprotected
   ([ADR-1235](1235-stored-secrets-and-grant-payloads-are-protected-by-a-key-hierarchy-under-an-external-root-key.md)),
   and assembling the `PersistedSecret`. `SecretType` is exactly the descriptor's key type. A certificate is an `rsa`
   or `ecc` key stored with the `x509` encoding.

2. **`ISecretImporter` turns supplied public material into a `PersistedSecret`.** `ImportSecret(SecretKeyImportRequest)`
   sits beside `ISecretGenerator` and takes public material in a named format. It derives the family and `KeySizeBits`
   and selects the `spki` or `x509` encoding. The descriptor parses PEM and certificate material. An importer that
   reads a public JWK, the `jwk` format of `SecretImportFormats`, as `IClientKeyImporter` and `IPublicJwksReader` do,
   reads it through its key type's JSON Web Key projection, which NCode.Jose holds, into the SubjectPublicKeyInfo or
   certificate the descriptor imports
   ([NCodeGroup/Jose ADR-1592](https://github.com/NCodeGroup/Jose/blob/v0.9.0/docs/decisions/1592-the-key-model-is-the-product-ncode-secrets-in-a-repository-of-its-own-and-a-keys-json-web-key-form-is-ncode-joses.md)
   decision 4).

3. **Import accepts public material only.** A JWK with `d`, a private PEM, a certificate with a private key and
   symmetric material are refused. Private import is another threat model, and a symmetric secret leaves the server
   only by its one-time reveal.

4. **Every secret owner can import.** `POST .../secrets/import` takes `ImportSecretRequest { SecretType, Format,
   KeyMaterial, ... }` on every owner, answers the material-free `SecretResource` and records the owner's
   secret-changed audit event. A client's and a dynamically registered client's keys are imported under the client-key
   policy ([ADR-1161](1161-every-owners-public-keys-have-one-source-and-are-imported-under-one-key-policy.md)).

## Options considered

- **Certificate-only import.** Rejected. A bare JWK is not a certificate, and wrapping it in a synthesized certificate
  fabricates metadata the party never supplied. JWK Sets carry bare JWKs, so the primary onboarding shape needs the
  encoding axis.
- **Public-ness in `SecretType`** (`rsa-public`, `ecc-public`). Rejected. It fragments the type taxonomy and forks the
  mapping from a type to a key class. Public versus private is orthogonal to the crypto family.
- **Trial import to detect SPKI or PKCS#8.** Rejected. It relies on exception control flow and leaves the stored form
  ambiguous. An explicit encoding is unambiguous.
- **Private-key import.** Rejected. Reversible storage of a private key is a separate threat model, and public
  onboarding does not need it.
- **A switch on the secret type in each persistence service.** Rejected. It repeats the descriptor's role and adds a
  seam to touch for every key type.
- **Trying RSA, then ECC.** Rejected. The format and key type are named, so guessing adds ambiguity and exception
  control flow.
- **Chosen.** Persistence services that delegate to the key type's descriptor, an explicit `SecretEncoding` and
  public-only import.

## Consequences

- A relying party's JWK, PEM or certificate is a persisted `SecretKey` that round-trips through the store and that
  client authentication and JAR verification consume.
- Import is a deterministic operation over supplied bytes. It makes no outbound request, so it has no SSRF surface.
- The persistence services generate, import and store a key type a consumer registers without a change of their own.
- The importer accepts public material only, so no private or symmetric material enters through an import path.
- Tests cover the serializer's dispatch on `(SecretType, SecretEncoding)`, the refusal of private and symmetric material
  and the import endpoint on each owner.

## References

- [`src/NCode.Secrets.Abstractions/KeyTypes/ISecretKeyTypeDescriptor.cs`](https://github.com/NCodeGroup/Secrets/blob/v0.1.0/src/NCode.Secrets.Abstractions/KeyTypes/ISecretKeyTypeDescriptor.cs)
  and
  [`src/NCode.Secrets.Abstractions/KeyTypes/ISecretKeyTypeCatalog.cs`](https://github.com/NCodeGroup/Secrets/blob/v0.1.0/src/NCode.Secrets.Abstractions/KeyTypes/ISecretKeyTypeCatalog.cs)
- [`src/NCode.Secrets.Abstractions/SecretEncodings.cs`](https://github.com/NCodeGroup/Secrets/blob/v0.1.0/src/NCode.Secrets.Abstractions/SecretEncodings.cs)
  and
  [`src/NCode.Secrets.Abstractions/KeyMaterial/SecretKeyImportFormats.cs`](https://github.com/NCodeGroup/Secrets/blob/v0.1.0/src/NCode.Secrets.Abstractions/KeyMaterial/SecretKeyImportFormats.cs)
- `src/NCode.Identity.Secrets.Persistence.Abstractions/ISecretImporter.cs`
- [ADR-1050](1050-a-secret-is-generated-by-the-server-revealed-once-and-never-cached.md),
  [ADR-1150](1150-vocabularies-are-open-unless-provably-closed.md),
  [ADR-1161](1161-every-owners-public-keys-have-one-source-and-are-imported-under-one-key-policy.md),
  [ADR-1266](1266-binary-data-uses-bufferfactory-rentals-with-explicit-sensitivity-and-text-only-strict-encodings.md)
- [RFC 8705](https://www.rfc-editor.org/rfc/rfc8705), OpenID Connect Core section 9
