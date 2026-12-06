# 1544. The NCode.Jose packages reference only each other and an allowed set of packages, and the build enforces it

- **Status:** Accepted
- **Date:** 2026-12-03
- **Deciders:** NCode Group

## Context

The product's projects live in this repository until the product's repository holds them. A project reference across the
boundary compiles and passes review, and the move finds it.
[ADR-1385](1385-no-shipping-package-replaces-its-consumers-logging-generator-or-carries-microsoft-extensions-http-resilience.md)
and [ADR-1197](1197-telemetry-has-one-owner-per-signal-bounded-attributes-and-spans-that-mirror-their-histograms.md)
hold such rules with MSBuild targets in [`Directory.Build.targets`](../../Directory.Build.targets) that fail the build
after `ResolveReferences` (`RejectLoggingGeneratorReplacement`, `RejectOpenTelemetryOutsideItsPackage`), and
[`build/tests/build-guards.tests.ps1`](../../build/tests/build-guards.tests.ps1) proves them.

Beyond each other, the stack's projects reference the packages decision 2 allows, the registration builder
`NCode.Registration` among them.

## Decision

**NCode.Jose is nineteen packages that reference each other, the registration builder and an allowed set of packages,
and nothing else. While they live in this repository, one MSBuild target fails the build of any of them, or of their
test and benchmark projects, that references anything outside that set.**

1. **The packages**, with their `.Tests` projects and the EdDSA benchmark project:
   - `NCode.Jose.Json` and `NCode.Jose.Time`
     ([ADR-1543](1543-the-json-value-model-and-the-whole-second-time-helpers-go-with-ncode-jose-and-the-payload-serializer-and-periods-stay.md));
   - `NCode.Jwk`;
   - `NCode.Jose.Secrets.Abstractions` and `NCode.Jose.Secrets`
     ([ADR-1539](1539-the-key-model-is-a-package-pair-of-ncode-jose-and-secrets-management-stays-in-ncode-identity-and-builds-on-it.md));
   - `NCode.Jose.Secrets.AwsKms`, `.AzureKeyVault` and `.GoogleCloudKms`
     ([ADR-1542](1542-each-key-management-service-has-a-remote-key-provider-package-in-ncode-jose-and-a-key-wrapper-package-in-ncode-identity.md));
   - `NCode.Jose.Abstractions`, `NCode.Jose`, `NCode.Jose.EdDsa` and `NCode.Jose.Secp256k1`;
   - `NCode.Jwt.Abstractions`, `NCode.Jwt` and `NCode.Jwt.SdJwt`;
   - `NCode.Cose.Abstractions`, `NCode.Cose`, `NCode.Cwt.Abstractions` and `NCode.Cwt`.
2. **Allowed packages:**
   - the base class library;
   - `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Options`,
     `Microsoft.Extensions.Primitives`, `Microsoft.Extensions.Logging` and `Microsoft.Extensions.Configuration.Binder`;
   - `System.Formats.Cbor`;
   - `Nerdbank.Streams`;
   - `NCode.Buffers`, `NCode.Disposables`, `NCode.PropertyBag`, `NCode.LiveCollections`,
     `NCode.LiveCollections.Abstractions` and `NCode.Registration`
     ([ADR-1541](1541-the-registration-builder-is-ncode-registration-a-standalone-package-in-a-repository-of-its-own.md));
   - a service's SDK in its provider package alone: `AWSSDK.KeyManagementService` and `AWSSDK.SecurityToken` in
     `NCode.Jose.Secrets.AwsKms`, `Azure.Identity` and `Azure.Security.KeyVault.Keys` in
     `NCode.Jose.Secrets.AzureKeyVault`, `Google.Cloud.Kms.V1` in `NCode.Jose.Secrets.GoogleCloudKms`;
   - any package referenced with `PrivateAssets="all"`, such as `JetBrains.Annotations`, which no consumer receives.
3. **Refused.** Any NCode.Identity project, `NCode.Identity.Registration` among them (ADR-1541); any
   `Microsoft.AspNetCore.*` package and any `FrameworkReference`; `NCode.Extensions.DataProtection` ([NCodeGroup/Jose ADR-1540](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1540-a-secret-keys-private-material-stays-encrypted-in-memory-under-a-per-process-aes-gcm-key-behind-the-key-models-seam.md)).
4. **The check.** One file, `build/NCode.Jose.Boundary.targets`, imported by `Directory.Build.targets`, lists the
   packages as `NCodeJoseProject` items and the allowed packages as `NCodeJoseAllowedPackage` items, with `Project`
   metadata on an SDK one package alone may take. Its target `RequireNCodeJoseBoundary` runs after `ResolveReferences`
   for a project the list names and for that project's `.Tests` and `.Benchmarks` projects. It fails a shipping project
   with a `ProjectReference` outside the list, a `PackageReference` outside the allowed list or outside its `Project`,
   or a `FrameworkReference`; it fails a test or benchmark project with a `ProjectReference` outside the list. A
   reference with `PrivateAssets="all"`, such as the repository's analyzers, and a reference the SDK or
   `Directory.Packages.props` adds reach no consumer, and the target skips them. Its target `RequireNCodeJoseNamespaces`
   fails the same projects when the root namespace or a namespace a source file declares does not start with the package
   ID without `.Abstractions`
   ([NCodeGroup/Jose ADR-1538](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1538-the-jose-stack-is-the-ncode-jose-product-and-its-packages-are-named-for-the-specifications-they-implement.md)
   decision 5). Each error names the project, the reference or the file, and its record, and
   `build/tests/build-guards.tests.ps1` proves that a reference across the boundary and a namespace outside the package
   ID fail the build.
5. **Direction.** NCode.Identity's packages reference the product's as any consumer does; a reference the other way
   fails the build.
6. **Direct references.** The check reads the references a project declares; an allowed package's own dependencies are
   that package's choice.
7. **After the move** the product's repository holds no NCode.Identity project to reference, and the move deletes the
   file and the target.

## Options considered

- **Review alone.** Rejected: a reference across the boundary compiles and reads as ordinary in review.
- **An architecture test over the built assemblies.** Rejected: it sees only the references the compiler kept.
- **Names by prefix** (`NCode.Jose`, `NCode.Jwt`, …). Rejected: the product has several roots, and a list names exactly.
- **Every transitive reference checked.** Rejected: the product chooses its direct references, and an allowed package
  chooses its own.
- **One list and one MSBuild target (chosen).**

## Consequences

- [#1018](https://github.com/NCodeGroup/identity/issues/1018) adds the file, the target and the test with the renames.
- A dependency the product takes is one line of the allowed list, reviewed as such.
- Smell: an allowed package a console or worker consumer would object to, such as an ASP.NET Core package, or an
  exception for an NCode.Identity project.

## References

- [ADR-1197](1197-telemetry-has-one-owner-per-signal-bounded-attributes-and-spans-that-mirror-their-histograms.md) — the
  OpenTelemetry guard
- [ADR-1385](1385-no-shipping-package-replaces-its-consumers-logging-generator-or-carries-microsoft-extensions-http-resilience.md)
  — the logging generator guard
- [ADR-1501](1501-a-projects-top-level-folder-and-name-say-whether-it-ships-and-what-it-is.md) — the folder and name
  that say whether a project ships
- [NCodeGroup/Jose ADR-1538](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1538-the-jose-stack-is-the-ncode-jose-product-and-its-packages-are-named-for-the-specifications-they-implement.md)
  — the product's package names
- [ADR-1539](1539-the-key-model-is-a-package-pair-of-ncode-jose-and-secrets-management-stays-in-ncode-identity-and-builds-on-it.md)
  — the key model
- [NCodeGroup/Jose ADR-1540](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1540-a-secret-keys-private-material-stays-encrypted-in-memory-under-a-per-process-aes-gcm-key-behind-the-key-models-seam.md)
  — the in-memory key material
- [ADR-1541](1541-the-registration-builder-is-ncode-registration-a-standalone-package-in-a-repository-of-its-own.md) —
  the registration builder
- [ADR-1542](1542-each-key-management-service-has-a-remote-key-provider-package-in-ncode-jose-and-a-key-wrapper-package-in-ncode-identity.md)
  — the key management service adapters
- [ADR-1543](1543-the-json-value-model-and-the-whole-second-time-helpers-go-with-ncode-jose-and-the-payload-serializer-and-periods-stay.md)
  — the JSON and time packages
- [`Directory.Build.targets`](../../Directory.Build.targets) — the build guards
- [`build/tests/build-guards.tests.ps1`](../../build/tests/build-guards.tests.ps1) — the proof of the guards
- [#1018](https://github.com/NCodeGroup/identity/issues/1018) (builds this decision)
- [#1012](https://github.com/NCodeGroup/identity/issues/1012) (this decision)
