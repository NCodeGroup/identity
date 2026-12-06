# 1541. The registration builder is NCode.Registration, a standalone package in a repository of its own

- **Status:** Accepted
- **Date:** 2026-12-03
- **Deciders:** NCode Group

## Context

Registration proves each prerequisite at compile time: every `Add…Library()` returns `IServiceBuilder<TMarker>`, and a
library's registration extends the builder of the library it needs
([ADR-1069](1069-di-registration-proves-every-prerequisite-at-compile-time-through-marker-builders.md)). The builder
types decision 1 lists and `StrictConfigurationBindingExtensions`
([ADR-1137](1137-configuration-binds-strictly-and-every-option-timer-period-and-retention-is-validated-at-startup.md))
name no NCode.Identity concept.

The product's registrations use `IServiceBuilder<TMarker>` with the markers `JoseLibrary`, `JwtLibrary`, `CoseLibrary`,
`CwtLibrary` and `SecretsLibrary`, and `TryAddEnumerableInstance`; its KMS providers bind options with `BindStrictly`.
Only NCode.Identity's protocol client, server, ASP.NET Core helpers, directory, Valkey adapter and hosts use
`IStartupPrerequisite` and `HealthCheckTags`.

NCode's general libraries, such as NCode.Buffers and NCode.Disposables, ship from repositories of their own, and
[ADR-1500](1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)
decision 1 gives a package an `NCode.*` name of its own once a second product consumes it.

## Decision

**The registration builder is the package `NCode.Registration`, in the public repository `NCodeGroup/Registration` with
versioning of its own. NCode.Jose and NCode.Identity both reference it, and `NCode.Identity.Registration` keeps only
NCode.Identity's host composition contracts.**

1. **Contents.** `NCode.Registration`, namespace `NCode.Registration`, holds `IRegistrationMarker<TMarker>`,
   `IServiceBuilder`, `IServiceBuilder<TMarker>`, `ServiceBuilder<TMarker>`, `ServiceCollectionExtensions` and
   `StrictConfigurationBindingExtensions` under their names, and references only
   `Microsoft.Extensions.DependencyInjection.Abstractions` and `Microsoft.Extensions.Configuration.Binder`.
2. **What stays.** `NCode.Identity.Registration` keeps `IStartupPrerequisite` and `HealthCheckTags`, which only
   NCode.Identity's composition uses, and `NCode.Identity.Registration.AspNetCore` keeps endpoint registration.
3. **Markers stay with their libraries.** Each marker stays in its library's `.Abstractions` package, and the
   compile-time proof of ADR-1069 holds for the product's consumers.
4. **Publication.** `NCodeGroup/Registration` is made from the project template and publishes `NCode.Registration` to
   nuget.org. This repository takes the version `Directory.Packages.props` pins, and the product's packages reference no
   NCode.Identity project
   ([ADR-1544](1544-the-ncode-jose-packages-reference-only-each-other-and-an-allowed-set-of-packages-and-the-build-enforces-it.md)).

## Options considered

- **A standalone NCode package in a repository of its own (chosen).**
- **A package the product's repository ships.** Rejected: every NCode.Identity package would take a JOSE product's
  package to compose its services.
- **Plain `IServiceCollection` extensions in the product, under NCode.Identity's marker builder.** Rejected: the
  product's consumers lose ADR-1069's compile-time proof.
- **`IStartupPrerequisite` and `HealthCheckTags` in `NCode.Registration` too.** Rejected: no library outside
  NCode.Identity uses them.

## Consequences

- A change to the builder is a release of `NCodeGroup/Registration`, which this repository takes by raising the version
  `Directory.Packages.props` pins. `ServiceBuilder<TMarker>` is sealed, so a composition root's builder implements
  `IServiceBuilder<TMarker>` itself
  ([ADR-1069](1069-di-registration-proves-every-prerequisite-at-compile-time-through-marker-builders.md)).
- Smell: a type in `NCode.Registration` that names an NCode.Identity concept, or a type in `NCode.Identity.Registration`
  that a library outside NCode.Identity uses.

## References

- [ADR-1069](1069-di-registration-proves-every-prerequisite-at-compile-time-through-marker-builders.md) — the marker
  builders
- [ADR-1137](1137-configuration-binds-strictly-and-every-option-timer-period-and-retention-is-validated-at-startup.md) —
  strict configuration binding
- [ADR-1500](1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)
  — the package naming rule
- [NCodeGroup/Jose ADR-1538](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1538-the-jose-stack-is-the-ncode-jose-product-and-its-packages-are-named-for-the-specifications-they-implement.md)
  — the product's package names
- [`IRegistrationMarker`](https://github.com/NCodeGroup/Registration/blob/v0.1.0/src/NCode.Registration/IRegistrationMarker.cs)
  — the marker contract
- [`ServiceBuilder`](https://github.com/NCodeGroup/Registration/blob/v0.1.0/src/NCode.Registration/ServiceBuilder.cs) —
  the builder
- [`StrictConfigurationBindingExtensions`](https://github.com/NCodeGroup/Registration/blob/v0.1.0/src/NCode.Registration/StrictConfigurationBindingExtensions.cs)
  — the strict binding helper
- [#1012](https://github.com/NCodeGroup/identity/issues/1012) (this decision)
