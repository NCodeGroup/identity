# 1538. The JOSE stack is the NCode.Jose product, and its packages are named for the specifications they implement

- **Status:** Accepted
- **Date:** 2026-12-03
- **Deciders:** NCode Group

## Context

The JOSE, JWT, JWK, SD-JWT, COSE and CWT packages are general purpose: none references OpenID, settings, tenants or
ASP.NET Core hosting, and a consumer that signs, encrypts or validates tokens needs no identity server. They ship as a
product of their own, which NCode.Identity consumes like any other consumer.

[ADR-1500](1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)
names every package here under `NCode.Identity`, and gives a package an `NCode.*` name of its own only when a second
product consumes it from a repository with its own versioning; its rule of one capability per `.Abstractions` and
implementation pair fits any NCode product.

NCode's libraries are `NCode.<Name>`, each in a repository named without `NCode.`, such as `NCode.Buffers` in
`NCodeGroup/Buffers`. nuget.org lists no `NCode.Jose`, `NCode.Jwt`, `NCode.Jwk`, `NCode.Cose` or `NCode.Cwt`, and the
`NCode` ID prefix is the NCode Group's
([ADR-1502](1502-code-a-self-hoster-could-use-is-public-and-identity-holds-the-products-and-platforms-decisions.md)
decision 7).

## Decision

**The JOSE stack is the product NCode.Jose, in the public repository `NCodeGroup/Jose`. A package that implements a
specification is named for it under `NCode.`, a package that extends one is named under it, and a package the whole
product shares takes the prefix `NCode.Jose.`.**

1. **The product.** `NCode.Jose`, repository `NCodeGroup/Jose`. JOSE names its base layer: JWS, JWE, JWK, JWA and JWT
   are JOSE's specifications, and COSE and CWT are built over the same algorithms and keys
   ([ADR-1409](1409-cose-messages-are-an-opt-in-package-family-over-system-formats-cbor-and-the-familys-keys-and-algorithms.md)).
2. **A specification's packages.** `NCode.Jwk`; `NCode.Jose.Abstractions` and `NCode.Jose`; `NCode.Jwt.Abstractions` and
   `NCode.Jwt`; `NCode.Cose.Abstractions` and `NCode.Cose`; `NCode.Cwt.Abstractions` and `NCode.Cwt`.
3. **An extension is named under what it extends.** An opt-in package takes the name of the capability whose builder it
   extends or whose contract it implements: `NCode.Jose.EdDsa` and `NCode.Jose.Secp256k1` extend
   `IServiceBuilder<JoseLibrary>`; `NCode.Jwt.SdJwt` extends `IServiceBuilder<JwtLibrary>`
   ([ADR-1405](1405-selective-disclosure-jwts-are-an-opt-in-package-that-issues-presents-and-verifies-over-the-jwt-validator.md));
   `NCode.Jose.Secrets.AwsKms`, `NCode.Jose.Secrets.AzureKeyVault` and `NCode.Jose.Secrets.GoogleCloudKms` implement the
   key model's `IRemoteKeyProvider`.
4. **Shared packages take `NCode.Jose.`.** `NCode.Jose.Json` (the JSON value model and strict readers),
   `NCode.Jose.Time` (the whole-second `NumericDate` helpers), and the key model's pair
   `NCode.Jose.Secrets.Abstractions` and `NCode.Jose.Secrets` (keys, key types, key material, key collections and the
   remote-key contracts), which keeps the vocabulary of its types: `SecretKey`, `SecretsLibrary`, `AddSecretsLibrary()`.
5. **Namespaces.** A package's root namespace is its ID without `.Abstractions`, so a pair is one namespace across two
   assemblies (ADR-1500 decision 2), and each folder is a sub-namespace under that root, such as
   `NCode.Jose.Algorithms`, `NCode.Jwt.SdJwt.Issuance` and `NCode.Jose.Secrets.Keys`; a test or benchmark project
   declares its namespaces under the root of the package it covers. Types, markers and registration methods keep their
   names: `JoseLibrary`, `JwtLibrary`, `CoseLibrary`, `CwtLibrary`, `SecretsLibrary`, `AddJoseLibrary()`, `AddSdJwt()`.
   The build fails a project of the product that declares a namespace outside its root
   ([ADR-1544](1544-the-ncode-jose-packages-reference-only-each-other-and-an-allowed-set-of-packages-and-the-build-enforces-it.md)
   decision 4).
6. **Tests and benchmarks** take the package's name with `.Tests` or `.Benchmarks`.
7. **Everything else keeps `NCode.Identity`.** Secrets management, the persisted-payload serializer, timer and time
   periods, the KMS key wrappers and every other package keep ADR-1500's names.

## Options considered

- **A family rooted at NCode.Jose (chosen).**
- **One umbrella prefix over every capability**, such as `NCode.Jose.Jwt` and `NCode.Jose.Cose`, or a generic
  `NCode.Tokens.*`. Rejected: every name gains a segment no consumer searches for, `Jose` misnames COSE and CWT, and a
  generic word names no specification.
- **The `NCode.Identity` names.** Rejected: a token library would read as part of the identity server.
- **`NCode.Jose.SdJwt`.** Rejected: SD-JWT extends the JWT library's builder, and the name says what a package extends.
- **`NCode.Jose.Keys` for the key model.** Rejected: its `Keys` folder becomes `NCode.Jose.Keys.Keys`, and its types are
  named `SecretKey`.

## Consequences

- [#1018](https://github.com/NCodeGroup/identity/issues/1018) renames the projects, folders, assemblies, namespaces,
  test projects, public API files and solution entries, and rewrites ADR-1500 decisions 1, 5, 6 and 7 and the records
  and readmes that name the packages.
- The names are settled before the product's first nuget.org publish, so no package ID changes after it.
- Smell: a product package whose name names no specification it implements or extends and does not start `NCode.Jose.`,
  or a type of the product in an `NCode.Identity` namespace.

## References

- [ADR-1500](1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)
  — the one-capability pair and the `NCode.Identity` prefix
- [ADR-1502](1502-code-a-self-hoster-could-use-is-public-and-identity-holds-the-products-and-platforms-decisions.md) —
  the `NCode` ID prefix
- [ADR-1069](1069-di-registration-proves-every-prerequisite-at-compile-time-through-marker-builders.md) — markers
- [ADR-1405](1405-selective-disclosure-jwts-are-an-opt-in-package-that-issues-presents-and-verifies-over-the-jwt-validator.md)
  — SD-JWT as an opt-in package
- [ADR-1409](1409-cose-messages-are-an-opt-in-package-family-over-system-formats-cbor-and-the-familys-keys-and-algorithms.md)
  — the COSE package family
- [#1018](https://github.com/NCodeGroup/identity/issues/1018) (the rename)
