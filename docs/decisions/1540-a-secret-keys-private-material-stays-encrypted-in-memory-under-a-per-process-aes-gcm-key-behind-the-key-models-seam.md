# 1540. A secret key's private material stays encrypted in memory under a per-process AES-GCM key behind the key model's seam

- **Status:** Accepted
- **Date:** 2026-12-03
- **Deciders:** NCode Group

## Context

Every `SecretKey` that holds private material, the default RSA, EC, AKP and symmetric keys and the EdDSA package's OKP
keys, holds it protected by an `IDataProtector` from `NCode.Extensions.DataProtection`, whose default
`DefaultSecretKeyDataProtectorFactory` wraps an `EphemeralDataProtectionProvider`, and unprotects it for each use. That
carries ASP.NET Core Data Protection into the key model and the EdDSA package; `NCode.Identity.Jose` also references
`Microsoft.AspNetCore.DataProtection`, which none of its code uses.

Data Protection's span interface, `ISpanDataProtector`, ships only in a Data Protection release that is not an LTS
release, and the family targets LTS releases only
([project-template ADR-0155](project-template/0155-dotnet-code-targets-only-lts-releases-and-prose-names-no-dotnet-version.md)),
so it is out of reach until [#1011](https://github.com/NCodeGroup/identity/issues/1011).

`BffPayloadProtector` protects BFF payloads with the base class library's `AesGcm` (32-byte key, 12-byte random nonce,
16-byte tag) into the caller's span.

Sensitive buffers are rented from `BufferFactory`, pinned and zeroed on return
([ADR-1266](1266-binary-data-uses-bufferfactory-rentals-with-explicit-sensitivity-and-text-only-strict-encodings.md)).

## Decision

**A secret key's private material stays encrypted in memory. The key model owns the seam that protects it,
`ISecretKeyMaterialProtector`, which reads a span and writes into the caller's span; its default is AES-256-GCM under a
random key made once per process, and no package of the product references ASP.NET Core Data Protection.**

1. **Why it is encrypted.** Defence in depth: a memory dump, a crash report, a swap or hibernation file, or a heap page
   the garbage collector copied holds ciphertext, and plaintext exists only in a pinned, zeroed rental for one
   operation, so reading a key from such an image takes finding the per-process key in it and applying it.
2. **What it does not protect against.** Code running in the process, which can call the seam or read the per-process
   key; and the copies a native key handle (`RSA`, `ECDsa`, `ECDiffieHellman`, `MLDsa`) makes of the plaintext while it
   is alive for an operation, which the platform's cryptographic library holds and zeroes on its own terms.
3. **The seam.** `ISecretKeyMaterialProtector` in `NCode.Jose.Secrets.Abstractions`, namespace
   `NCode.Jose.Secrets.KeyMaterial`, is what every key type, key type descriptor and the key factory take in place of
   `IDataProtector`; the `SecretKeyMaterialProtector` delegate goes, and a caller rents the plaintext destination as
   sensitive. Its members:
   - `int GetProtectedLength(int plaintextLength)`
   - `int Protect(ReadOnlySpan<byte> plaintext, Span<byte> destination)`, returning the bytes written
   - `int GetPlaintextLength(int protectedLength)`
   - `int Unprotect(ReadOnlySpan<byte> protectedData, Span<byte> destination)`, returning the bytes written and throwing
     `CryptographicException` when the tag does not verify
4. **The default.** `DefaultSecretKeyMaterialProtector` in `NCode.Jose.Secrets`, registered by `AddSecretsLibrary()`
   with `TryAddSingleton`, so a replacement registered first is used: AES-256-GCM through `AesGcm`; a 32-byte key from
   `RandomNumberGenerator`, made once when the singleton is constructed, held in a pinned buffer zeroed on dispose,
   never stored or exported; a fresh 12-byte random nonce per protection and a 16-byte tag; the protected form
   `nonce ‖ ciphertext ‖ tag`, 28 bytes longer than the material. A key is protected once, when it is created or loaded,
   so a process stays far below the 2³² random nonces one AES-GCM key allows, and material protected in one process is
   unreadable in another.
5. **No Data Protection in the product.** The key model, `NCode.Jose.EdDsa` and `NCode.Jose` reference no
   `Microsoft.AspNetCore.DataProtection` package and no `NCode.Extensions.DataProtection`. NCode.Identity's other Data
   Protection uses, cookies, BFF sessions and the key ring under the master key, are not the key model's and stay on
   ASP.NET Core Data Protection.

## Options considered

- **Plaintext in pinned, zeroed buffers alone.** Rejected: every dump, swap file and crash report holds every private
  key in the clear.
- **`ISpanDataProtector`.** Rejected: out of reach of the family's LTS targets until #1011, and it keeps ASP.NET Core
  Data Protection in a key model that console and worker consumers take;
  [#1010](https://github.com/NCodeGroup/identity/issues/1010) moves NCode.Identity's own Data Protection uses to it.
- **`IDataProtector` under an ephemeral provider.** Rejected: it unprotects into arrays it allocates and carries Data
  Protection and its dependencies into the product.
- **Operating-system memory protection**, such as Windows' `CryptProtectMemory`. Rejected: one platform only.
- **The key model's span seam with an AES-GCM default under a random per-process key (chosen).**

## Consequences

- [#1014](https://github.com/NCodeGroup/identity/issues/1014) builds the seam and its default, moves every key type onto
  it, the EdDSA package's OKP keys included, and removes every `NCode.Extensions.DataProtection` reference and the key
  model's, EdDSA's and Jose's `Microsoft.AspNetCore.DataProtection` references.
- A host supplies its own protection by registering an `ISecretKeyMaterialProtector` before `AddSecretsLibrary()`, such
  as one over a hardware module.
- Smell: a key that holds private material in an unpinned array, a protector whose key comes from configuration or is
  stored, or a product package that references Data Protection.

## References

- [ADR-1266](1266-binary-data-uses-bufferfactory-rentals-with-explicit-sensitivity-and-text-only-strict-encodings.md) —
  the sensitive rentals
- [ADR-1538](1538-the-jose-stack-is-the-ncode-jose-product-and-its-packages-are-named-for-the-specifications-they-implement.md)
  — the product's package names
- [ADR-1539](1539-the-key-model-is-a-package-pair-of-ncode-jose-and-secrets-management-stays-in-ncode-identity-and-builds-on-it.md)
  — the key model's packages
- [project-template ADR-0155](project-template/0155-dotnet-code-targets-only-lts-releases-and-prose-names-no-dotnet-version.md)
  — LTS targets only
- [`DefaultSecretKeyDataProtectorFactory`](../../src/NCode.Identity.Secrets/KeyMaterial/DefaultSecretKeyDataProtectorFactory.cs)
  — the Data Protection default
- [`DataProtectorExtensions`](../../src/NCode.Identity.Secrets/KeyMaterial/DataProtectorExtensions.cs) — the protector's
  span helpers
- [`DefaultOkpSecretKey`](../../src/NCode.Identity.Jose.EdDsa/Keys/DefaultOkpSecretKey.cs) — an OKP key's protected
  material
- [`BffPayloadProtector`](../../src/NCode.Identity.Bff/Sessions/BffPayloadProtector.cs) — the `AesGcm` use
- [#1010](https://github.com/NCodeGroup/identity/issues/1010) (NCode.Identity's Data Protection uses)
- [#1011](https://github.com/NCodeGroup/identity/issues/1011) (the span interface)
- [#1014](https://github.com/NCodeGroup/identity/issues/1014) (the seam)
