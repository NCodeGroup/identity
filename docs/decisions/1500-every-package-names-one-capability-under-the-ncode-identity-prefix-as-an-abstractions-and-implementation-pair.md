# 1500. Every package names one capability under the NCode.Identity prefix, as an abstractions and implementation pair

- **Status:** Accepted
- **Date:** 2026-11-11
- **Deciders:** NCode Group

## Context

Every project of the family versions in lockstep from one `version.json`, and a package ID is permanent once it is on
nuget.org. A name without the `NCode.Identity` prefix claims a scope of its own, which lockstep versioning from this
repository does not give it.

The family is for developers who tweak and extend it
([ADR-1150](1150-vocabularies-are-open-unless-provably-closed.md)). A consumer implements, decorates or replaces one
capability by taking one package pair, so a package that mixes capabilities forces a consumer to take several to replace
one. Contracts that carry a heavy framework dependency force every consumer of the contract to take that framework too.

Some building blocks serve one technology for every package: JSON values, time periods and ASP.NET Core helpers. Two
packages that cannot reference each other need a shared home, and shared code that is not in a public package is copied
into each consumer. Abstractions hold no service logic, so a helper with service logic does not belong in an
`.Abstractions` package.

## Decision

**Every package carries the `NCode.Identity` prefix and names one capability; each capability ships an `.Abstractions`
package of contracts and an implementation beside it; the building blocks on one technology are foundation packages that
any package may reference.**

1. **Prefix.** Every package carries `NCode.Identity` in its project, folder, assembly, root namespace (and
   sub-namespaces such as `.Options`), test project, `InternalsVisibleTo`, public API files and solution entry. A
   package takes an `NCode.*` name of its own only when a second product consumes it, and then lives in a repository
   with its own versioning. The key model's pair, `NCode.Jose.Secrets.Abstractions` and `NCode.Jose.Secrets`, and the
   foundations `NCode.Jose.Json` and `NCode.Jose.Time` belong to the NCode.Jose product, which
   [ADR-1538](1538-the-jose-stack-is-the-ncode-jose-product-and-its-packages-are-named-for-the-specifications-they-implement.md)
   names, and carry that product's prefix in their project, folder, assembly, test project and solution entry
   ([ADR-1539](1539-the-key-model-is-a-package-pair-of-ncode-jose-and-secrets-management-stays-in-ncode-identity-and-builds-on-it.md),
   [ADR-1543](1543-the-json-value-model-and-the-whole-second-time-helpers-go-with-ncode-jose-and-the-payload-serializer-and-periods-stay.md)).
2. **Pairs.** A capability's `.Abstractions` package holds contracts and data, and the form rules of the values its
   contracts carry: pure checks and builders over the BCL and the family's `NCode.Buffers` library, such as
   `TenantIdentifierRules`, `CellLabelRules`, `AbsoluteUri`, `DatabaseRoleNameRules` with the Postgres identifier
   quoting and runtime-role grant statements built on it (`PostgresIdentifiers`, `RuntimeRoleGrants`), and the
   `ExpiringKeys` key shape, so every implementation of a contract applies one rule; it holds no service logic. The
   implementation shares its namespace, so a pair is one namespace across two assemblies. A capability whose
   implementation is one technology's names that implementation for its technology:
   `NCode.Identity.OpenId.Persistence.Abstractions` holds the OpenID provider's persisted models and store contracts,
   and `NCode.Identity.OpenId.Persistence.EntityFramework` and its slices hold their stores, so no package carries the
   capability's bare name without code
   ([ADR-1501](1501-a-projects-top-level-folder-and-name-say-whether-it-ships-and-what-it-is.md)).
3. **Implementations depend on abstractions.** An implementation references `*.Abstractions`, foundation packages and
   the composition builders `NCode.Identity.Registration` and `NCode.Identity.Registration.AspNetCore`, and collaborates
   with other capabilities through abstractions resolved from DI. Apart from the composition roots and hosts below and
   the layered references of decision 4, an implementation project references no other implementation project. It
   registers with `TryAdd*` from its `DefaultRegistration`, and its default type is named per
   [project-template ADR-0105](project-template/0105-the-canonical-implementation-is-named-defaultfoo.md). The
   composition roots (`AddIdentityServer()` in `NCode.Identity.Server`, `NCode.Identity.Bff.Server` and
   `NCode.Identity.ManagementConsole`) and the hosts under `hosts/` reference and wire the implementations. The DI
   shapes of a seam are
   [ADR-1001](1001-behavior-is-a-service-a-strategy-collection-or-a-mediator-seam-chosen-by-one-ladder.md)'s. A
   composition root hands the opt-in implementations it does not reference what only it knows through options in their
   `.Abstractions` packages: the server names its cell's name in `SharedStateOptions` and its cloud regions in
   `KeyResidencyOptions`, which the Valkey adapter and the AWS and Google Cloud key management service adapters apply.
4. **The layered references.** An Entity Framework slice references the Entity Framework framework it plugs into
   ([ADR-1052](1052-entity-framework-persistence-is-a-reusable-framework-that-domain-slices-plug-into.md)). A mail
   transport that submits MIME references `NCode.Identity.Mail.Mime`, registers through its `AddMimeMailTransport` and
   takes its `IMimeMessageFactory`, which builds the MIME form of a mail message that the SMTP and Amazon SES
   transports share, by constructor injection. Every other collaboration between implementations is through
   abstractions resolved from DI: `NCode.Identity.OpenId.Authentication` uses the OpenID core's services through
   `NCode.Identity.OpenId.Abstractions`, and the Entity Framework accounts slice uses the `IPasswordHasher` that a host
   registers with `AddDefaultPasswordHasher()` from `NCode.Identity.OpenId.Accounts`.
5. **Foundation packages.** `NCode.Identity.Json`, `NCode.Identity.Jwk`, `NCode.Identity.Time` and
   `NCode.Identity.AspNetCore(.Abstractions)` may be referenced by any package, and so may the NCode.Jose product's
   foundations `NCode.Jose.Json` and `NCode.Jose.Time`. A foundation package references only
   `NCode.Identity.Registration`, other foundation packages and the NCode.Jose foundations, and a new one needs a second
   package of the family that consumes it; a capability that only one package consumes belongs in that package.
6. **JSON.** `JsonElements`, in `NCode.Jose.Json`, is the one JSON helper home: `TryGetPropertyValue<T>`,
   `IsNullOrUndefined`, `OrEmptyObject` and `Parse`. `NCode.Identity.Json` holds the one serializer of the payloads the
   family stores at rest as JSON, `IPersistedPayloadSerializer` with `IPersistedPayloadUpcaster` and
   `PersistedPayloadVersionAttribute`, and its registration `AddPersistedPayloadSerializer()`, so every package that
   stores such a payload registers and uses the one serializer without referencing another implementation
   ([ADR-1543](1543-the-json-value-model-and-the-whole-second-time-helpers-go-with-ncode-jose-and-the-payload-serializer-and-periods-stay.md)).
7. **Time.** `NCode.Identity.Time` holds `TimerPeriod`, the range of periods a timer accepts, and `TimePeriod`, the span
   between two instants such as a token's lifetime, as two types. `NCode.Jose.Time` holds the whole-second helpers
   `WithPrecisionInSeconds()` on `DateTime` and `DateTimeOffset`, and `GetUtcNowWithPrecisionInSeconds()` and
   `GetTimestampWithPrecisionInSeconds()` on `TimeProvider`, so a stored time equals the `NumericDate` it round-trips
   through a JWT.
8. **ASP.NET Core.** `NCode.Identity.AspNetCore.Abstractions` holds `IResultExecutor<T>`, `IResultProvider`,
   `ISupportStatusCode`, `ISupportResponseHeaders`, `HttpResultException`, `HttpResultExtensions`, `UriDescriptor` and
   `IFrontChannelEndpointMetadata`, in namespace `NCode.Identity.AspNetCore`. `NCode.Identity.AspNetCore` holds HTTP
   helpers that name no identity concept, such as the no-store helpers (`NoStoreEndpointFilter`, `WithNoStore()`,
   `SetNoStore()`) that the authentication and management packages share. `AddIdentityServer()` and `AddIdentityBff()`
   register no host hardening: a host composes its own from `NCode.Identity.AspNetCore`
   ([ADR-1447](1447-each-host-composes-forwarded-header-trust-and-strict-transport-security-from-one-general-package.md)).
   The opt-in `NCode.Identity.AspNetCore.OpenTelemetry` package holds the OpenTelemetry metrics registration that a host
   opts in to
   ([ADR-1197](1197-telemetry-has-one-owner-per-signal-bounded-attributes-and-spans-that-mirror-their-histograms.md));
   it is not a foundation package, and only a host references it, so no package that a library references carries the
   OpenTelemetry SDK.
9. **Framework-free low tier.** Low-tier contract packages (settings, claims, cryptography, JOSE, secrets, persistence)
   carry no ASP.NET Core. The `Microsoft.AspNetCore.App` `FrameworkReference` sits only on abstractions whose contracts
   are HTTP types.
10. **Persistence.** `NCode.Identity.Persistence.Abstractions` holds every persistence contract, in the namespaces
    `NCode.Identity.Persistence` and `NCode.Identity.Persistence.Stores`, and `StoreManagerLibrary`. It also holds the
    default of the surrogate key seam, `ISurrogateKeyGenerator`, and its registration `AddSurrogateKeyGenerator()`: the
    default is the form rule of the keys the stores write, a UUIDv7 from `Guid.CreateVersion7()`, so the Entity
    Framework framework and the directory server mint keys through one registration without referencing each other
    ([ADR-1517](1517-internal-surrogate-keys-are-uuidv7-minted-in-process-behind-one-seam-and-never-reach-a-caller.md)).
    `PageCursorProtectorExtensions` is the form rule of a surrogate key's cursor position, 16 big-endian bytes, so every
    store and every `IPageCursorProtector` share it. `ISupportClone` lives in `NCode.Identity.OpenId.Abstractions`,
    namespace `NCode.Identity.OpenId.Messages`, beside `IOpenIdMessage`. The serializer of the payloads stored at rest as
    JSON is the JSON foundation's (decision 6).
11. **Settings, claims and cryptography.** `NCode.Identity.Settings`, `NCode.Identity.Claims` and
    `NCode.Identity.Cryptography`, each with its `.Abstractions` package, are flat, single-purpose pairs with the markers
    `SettingsLibrary`, `ClaimsLibrary` and `CryptographyLibrary`. Each `Add…Library()` extends a bare
    `IServiceCollection`, mints its marker and registers with `TryAdd*`; `AddSettingsLibrary()` also calls
    `AddCollectionProviders()`. `CryptoServiceExtensions` lives in `NCode.Identity.Cryptography.Abstractions`.
12. **The OpenID composition.** `AddOpenIdCoreLibrary(claimsBuilder, cryptographyBuilder)` extends
    `IServiceBuilder<SettingsLibrary>`; `AddOpenIdAuthenticationLibrary(joseBuilder)` and
    `AddOpenIdManagementLibrary()` extend `IServiceBuilder<OpenIdCoreLibrary>`. `IIdentityServerBuilder` exposes
    `SettingsLibraryBuilder`, `ClaimsLibraryBuilder` and `CryptographyLibraryBuilder`.
13. **Names and placement.** No package is named for who uses it (`.Common`, `.Shared`, `.Utilities`, `.Helpers`); it is
    named for its capability. Shared code lives in a public package, never in linked source. A type lives in the package
    whose capability it is, and a public type stays public. Where a package's repository and artifacts live is
    [ADR-1502](1502-code-a-self-hoster-could-use-is-public-and-identity-holds-the-products-and-platforms-decisions.md)'s.

## Options considered

- **Unprefixed names.** Rejected: they claim a scope of their own that lockstep versioning does not give.
- **Linked shared source.** Rejected: every consumer compiles its own copy.
- **A `.Common` package.** Rejected: it is named for who uses it, not for a capability.
- **One type for timer periods and time periods.** Rejected: they are different concepts, a range of accepted timer
  periods and the span between two instants.
- **Claims and cryptography contracts in `NCode.Identity.OpenId.Abstractions`.** Rejected: they are not OpenID
  capabilities, and a consumer of one would take the whole OpenID contract set.
- **An umbrella `NCode.Identity` package.** Rejected: it holds several capabilities in one, so a consumer cannot take
  one.
- **Implementation-to-implementation collaboration.** Rejected: it brings transitive dependencies, a meaningless package
  boundary and the loss of independent replaceability.
- **Contract and implementation in one package.** Rejected: any consumer of the contract must also take the
  implementation and its dependencies.
- **Inlining the whole-second truncation at each call site.** Rejected: the copies drift, and a stored time then differs
  from the `NumericDate` it round-trips through.
- **Abstractions and implementation pairs under the `NCode.Identity` prefix, with foundation packages.** Chosen: each
  capability is replaced by taking one pair, and shared code has a public home.

## Consequences

- A consumer replaces settings, claims or cryptography by taking one pair, and the OpenID libraries compose on the three
  builders.
- The package set is settled before the first nuget.org publish, so no package ID needs to change afterwards.
- A capability's implementation package exists once it has code: the build refuses a package under `src/` that holds
  none ([ADR-1501](1501-a-projects-top-level-folder-and-name-say-whether-it-ships-and-what-it-is.md)).
- A host that needs HSTS, forwarded headers or probes composes them from the public `NCode.Identity.AspNetCore`.
- A smell that the rule was chosen wrong: a foundation package only one package consumes, a package named for its user,
  or an implementation `.csproj` that references another implementation without a layered reason in decision 4.

## References

- Issue [#758](https://github.com/NCodeGroup/identity/issues/758).
- Issue [#966](https://github.com/NCodeGroup/identity/issues/966).
- [ADR-1001](1001-behavior-is-a-service-a-strategy-collection-or-a-mediator-seam-chosen-by-one-ladder.md),
  [ADR-1052](1052-entity-framework-persistence-is-a-reusable-framework-that-domain-slices-plug-into.md),
  [ADR-1150](1150-vocabularies-are-open-unless-provably-closed.md),
  [ADR-1447](1447-each-host-composes-forwarded-header-trust-and-strict-transport-security-from-one-general-package.md),
  [ADR-1502](1502-code-a-self-hoster-could-use-is-public-and-identity-holds-the-products-and-platforms-decisions.md)
- [project-template ADR-0104](project-template/0104-no-cross-assembly-internalsvisibleto.md),
  [project-template ADR-0105](project-template/0105-the-canonical-implementation-is-named-defaultfoo.md)
- [`csharp-production.instructions.md`](../../.github/instructions/csharp-production.instructions.md) §2, §4.
