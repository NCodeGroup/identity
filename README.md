<h1>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="brand/lockup/ncode-identity-lockup-light.svg">
    <img src="brand/lockup/ncode-identity-lockup-blue.svg" alt="NCode Identity" height="56">
  </picture>
</h1>

[![.NET CI](https://github.com/NCodeGroup/identity/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/NCodeGroup/identity/actions/workflows/ci.yml)
[![Frontend CI](https://github.com/NCodeGroup/identity/actions/workflows/frontend.yml/badge.svg?branch=main)](https://github.com/NCodeGroup/identity/actions/workflows/frontend.yml)
[![codecov](https://codecov.io/gh/NCodeGroup/identity/graph/badge.svg?branch=main)](https://codecov.io/gh/NCodeGroup/identity)
[![License: Apache 2.0](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](LICENSE.txt)
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4)](global.json)

An **OpenID Connect** and **OAuth 2.x** provider for .NET, built as a family of independently-published libraries plus
a runnable reference server. It is not a framework you host as-is: the protocol model, the cryptography, the
persistence, and the composition are separate packages, so a host takes the layers it needs and replaces the rest
through public contracts.

> [!WARNING]
> **Greenfield, pre-release, under active development.** Nothing is shipped — no stable release; every release is a
> `0.x.y` pre-release version. **Anything can break at any time**: the public API, settings names, database schema, and
> token formats all change without a deprecation cycle or migration path. Breaking changes land as clean cutovers rather
> than compatibility shims
> ([ADR-1025](docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
> Do not use this in production, and do not depend on anything here staying put.

Issues and discussion are welcome, and code is by invitation while the design settles, as
[CONTRIBUTING.md](CONTRIBUTING.md) says.

## Status

| Aspect         | Where it stands                                                                                  |
| -------------- | ------------------------------------------------------------------------------------------------ |
| **Stage**      | Pre-1.0, greenfield, actively developed                                                           |
| **Published**  | A `0.x.y` release per shipped plan, tagged on `main`: its images, charts and OpenAPI document on GHCR, and the packages of the releases a maintainer publishes on nuget.org; no stable release |
| **Stability**  | None promised; public API, schema, and token formats are all free to change                       |
| **Certified**  | Not yet — OpenID Foundation conformance work is in progress ([#124](https://github.com/NCodeGroup/identity/issues/124))  |
| **Target**     | .NET 10                                                                                           |
| **Repository** | The product's public repository; the platform's infrastructure is [`NCodeGroup/identity-platform`](https://github.com/NCodeGroup/identity-platform) ([Repositories](#repositories)) |

The whole family is versioned in lockstep from a single [`version.json`](version.json)
([ADR-1003](docs/decisions/1003-the-family-versions-in-lockstep-from-one-version-json-and-ships-source-linked-symbol-packages.md)), and its packages, hosts, images
and chart, with the frontend the console image builds, live together in this repository.

## Why

Most .NET options ask you to accept one opinion about storage, one about the user model, and one about the UI. This
family inverts that: every seam is a public contract with a default implementation you can swap, the security defaults
follow current authoritative guidance rather than historical compatibility, and the data model follows **Auth0's**
familiar shapes (tenants, resource servers, scopes, client grants) while offering finer-grained, data-driven control
where that is cheap to do.

Two consequences worth knowing up front:

- **Secure by default, permissive by configuration.** Authorization code + PKCE is the interactive path: the baseline
  advertises `response_types_supported` as **`code` only**, so the implicit and hybrid combinations that
  [RFC 9700] and OAuth 2.1 remove are off unless an operator deliberately widens the setting. Anonymous dynamic client
  registration is off, and capabilities that weaken posture are opt-in and advertised only when enabled
  ([ADR-1010](docs/decisions/1010-settings-merge-as-ceilings-and-floors-unset-lists-restrict-nothing-and-a-secure-baseline-supplies-defaults.md)). The resource-owner password grant exists for
  hosts that genuinely need it, but it is a separate opt-in registration rather than part of the default composition.
- **Settings are a merge lattice, not a flag soup.** Platform, team, tenant, resource-server and client settings merge through
  declared rules (a floor cannot be raised by a child, a ceiling cannot be exceeded), so a tenant cannot configure its
  way out of a platform- or team-level security decision
  ([ADR-1148](docs/decisions/1148-a-scope-selects-security-profiles-that-accumulate-down-the-cascade-as-ceilings-defaults-and-requirements.md)).

## What works today

**Grants and endpoints** — authorization code with PKCE, refresh token (with rotation and reuse detection), client
credentials, device authorization ([RFC 8628]), CIBA, token exchange ([RFC 8693]), pushed authorization requests
([RFC 9126]), dynamic client registration ([RFC 7591]/[RFC 7592]), token revocation, audience-restricted token
introspection with JWT responses ([RFC 9701]), UserInfo, discovery, JWKS, and RP-initiated / front-channel /
back-channel logout.

**Client authentication** — `private_key_jwt`, `client_secret_basic` / `_post` / `_jwt`, and mutual TLS
(`tls_client_auth` and `self_signed_tls_client_auth`, [RFC 8705]), with a deployment-agnostic certificate resolver that
reads either the connection certificate or a trusted forwarded header.

**Token security** — sender-constrained access tokens via **DPoP** ([RFC 9449]) and mutual-TLS `cnf.x5t#S256`,
resource indicators ([RFC 8707]), pairwise subject identifiers, ACR and conditional `auth_time`, and a **FAPI 2.0**
security-profile ceiling that tightens the lattice in one move.

**JOSE / JWT** — a from-scratch JWS/JWE/JWT implementation (`NCode.Jose`) from the NCode.Jose product with first-class
JWK/JWKS and thumbprints, requirement-and-handler style validation, strict RFC 7519 `NumericDate` handling, **EdDSA**
(Ed25519 / Ed448) signatures and **ECDH-ES** over X25519 / X448 as a clean-room opt-in package, **ES256K** (secp256k1)
as an opt-in package where the platform supports the curve, and **ML-DSA** post-quantum signatures through the BCL.

**COSE / CWT** — CBOR Object Signing and Encryption (`NCode.Cose`) from the NCode.Jose product and CBOR Web Tokens
(`NCode.Cwt`) from the NCode.Jose product as opt-in packages over the JOSE algorithms and the family's keys: all six
COSE message types, public COSE_Key conversion, and fail-closed CWT issuance and validation; see
[COSE and CWT](docs/capabilities/cose-and-cwt.md).

**Encryption at rest:** every stored secret is encrypted under a root key held in AWS KMS, Azure Key Vault or Google
Cloud KMS. That covers private keys, client secrets, grant payloads and the Data Protection key ring. Each tenant has
its own master key, so deleting a tenant crypto-shreds its data, and secret plaintext is kept in pinned memory that is
zeroed after use. See [Encryption at Rest](docs/capabilities/encryption-at-rest.md).

**Operations** — durable auditing with a publish-after-commit outbox, schema-versioned and upcastable at-rest grant
payloads, tenant-scoped data access enforced at the persistence layer, and a management API with resource-based
ownership authorization.

Known gaps, deferred decisions, and follow-ups are tracked in [GitHub issues](https://github.com/NCodeGroup/identity/issues) — including the fact that
independent **OpenID Foundation conformance certification** is still in progress, so nothing here claims to be
certified.

## Layout

A project's top-level folder says whether it ships ([ADR-1501](docs/decisions/1501-a-projects-top-level-folder-and-name-say-whether-it-ships-and-what-it-is.md)): the published packages are under `src/`, the deployables under `hosts/`, the repository's own analyzers under `analyzers/`, the web apps' pnpm workspace under `frontend/`, tests under `tests/` and benchmarks under `benchmarks/`.

| Area                 | Packages                                                                                                                           |
| -------------------- | ---------------------------------------------------------------------------------------------------------------------------------- |
| Foundation | `NCode.Identity.Json`, `NCode.Identity.Time`, `NCode.Identity.AspNetCore(.Abstractions)` |
| NCode.Jose (dependency) | NCodeGroup/Jose's packages from nuget.org: `NCode.Jose(.Abstractions)`, `.Jose.EdDsa`, `.Jose.Secp256k1`, `NCode.Jwt(.Abstractions)`, `.Jwt.SdJwt`, `NCode.Jwk`, `NCode.Cose(.Abstractions)`, `NCode.Cwt(.Abstractions)`, `NCode.Jose.Json`, `NCode.Jose.Time` |
| NCode.Secrets (dependency) | NCodeGroup/Secrets' packages from nuget.org: the key model `NCode.Secrets(.Abstractions)` and its providers `.Secrets.AwsKms`, `.AzureKeyVault`, `.GoogleCloudKms` |
| Secrets              | `NCode.Identity.Secrets.Abstractions`, `.Secrets.Persistence(.Abstractions)`, KMS key wrappers `.Secrets.AwsKms`, `.AzureKeyVault`, `.GoogleCloudKms` |
| Settings, claims, cryptography | `NCode.Identity.Settings(.Abstractions)`, `NCode.Identity.Claims(.Abstractions)`, `NCode.Identity.Cryptography(.Abstractions)` |
| OpenID protocol      | `NCode.Identity.OpenId.Abstractions`, `.Core`, `.Messages.Abstractions`                                                            |
| Endpoints & grants   | `NCode.Identity.OpenId.Authentication(.Abstractions)`, `.Authentication.Interactive(.Abstractions)`            |
| Management API       | `NCode.Identity.OpenId.Management(.Abstractions)`                                                                                  |
| Accounts             | `NCode.Identity.OpenId.Accounts*` (local-account store, ASP.NET Core Identity adapter, management)                                 |
| Global directory     | `NCode.Identity.OpenId.GlobalDirectory(.Abstractions)`, `.GlobalDirectory.Server` (the directory API)                              |
| Persistence          | `NCode.Identity.Persistence.Abstractions`, `NCode.Identity.OpenId.Persistence.Abstractions`, `NCode.Identity.OpenId.Persistence.EntityFramework` (with its `.Core` and `.Accounts` slices) |
| Protocol client      | `NCode.Identity.OpenId.Client(.Abstractions)`, `NCode.Identity.OpenId.Protocol.Abstractions`                                     |
| Backend for frontend | `NCode.Identity.Bff(.Abstractions)`, `.Bff.Protocol.Abstractions`, `.Bff.Server` (the turnkey `AddIdentityBff`), `.Bff.Blazor`, `.Bff.Blazor.Client` |
| Composition | `NCode.Identity.Registration(.AspNetCore)`, `NCode.Identity.Server`, `NCode.Identity.ManagementConsole`, `NCode.Identity.AspNetCore.OpenTelemetry` |

The deployables under `hosts/` are `NCode.Identity.OpenId.Host` with its `.Host.Database` and `.Host.MigrationService`,
`NCode.Identity.ManagementConsole.Host`, `NCode.Identity.OpenId.GlobalDirectory.Host` (the directory host, with a
`migrate` command) and `NCode.Identity.OpenId.LocalDev`.

The extensibility model — **service** vs **strategy collection** vs **mediator** — is
[ADR-1001](docs/decisions/1001-behavior-is-a-service-a-strategy-collection-or-a-mediator-seam-chosen-by-one-ladder.md).

## Repositories

The product spans the repositories below, and code is public when a self-hoster could use it.

| Repository                     | Visibility | Holds |
| ------------------------------ | ---------- | ----- |
| `NCodeGroup/identity`          | Public     | The product: the NuGet packages (`src/`), the deployables (`hosts/`), the host, console and directory images, the host chart (`charts/ncode-identity-host`), the web apps' pnpm workspace (`frontend/`), and the decisions and issues of the product and its platform ([ADR-1502](docs/decisions/1502-code-a-self-hoster-could-use-is-public-and-identity-holds-the-products-and-platforms-decisions.md)) |
| `NCodeGroup/identity-platform` | Public     | The reusable OpenTofu modules, Kustomize components and stacks, and the platform's live configuration for `lab` and `production` ([ADR-1132](docs/decisions/1132-platform-infrastructure-code-is-public-on-github-and-its-state-and-backups-live-in-aws.md), [ADR-1133](docs/decisions/1133-the-hosted-platform-runs-only-the-published-artifacts-it-offers-self-hosters.md)) |
| `NCodeGroup/identity-cloud`    | Private    | Only the managed offering's proprietary parts: billing and metering, sign-up, the customer portal, support tooling and private runbooks |

The decisions and issues of `identity-platform` live here, and `identity-cloud` keeps its private ones itself.

Repositories, packages (`NCode.Identity.*`), the chart and images (`ncode-identity-*`), the npm workspace packages
(`@ncodegroup/identity-*`, all private) and the domains (`ncodeid.*`) follow one naming scheme
([ADR-1502](docs/decisions/1502-code-a-self-hoster-could-use-is-public-and-identity-holds-the-products-and-platforms-decisions.md),
[GOVERNANCE.md](GOVERNANCE.md#repositories-and-naming)).

## Running the reference server

The `NCode.Identity.OpenId.Host` project is a complete OpenID Provider used as the reference composition and the local test bed.
[.NET Aspire](docs/decisions/1071-the-aspire-apphost-runs-the-local-stack-in-health-gated-order-after-checking-the-frontend-toolchain.md) orchestrates the whole stack — the provider, a
PostgreSQL container, the schema migration worker, and the frontend apps — with deterministic startup ordering:

```pwsh
dotnet tool restore                      # once per clone
./build/frontend-install.ps1             # once per clone (pinned Node via NVS + pinned pnpm + pnpm workspace)
dotnet run --project hosts/NCode.Identity.OpenId.LocalDev
```

That brings up the provider at `https://localhost:5001`, the management console at `https://localhost:5005`, the flow
explorer, and the conformance posture dashboard. See [`frontend/README.md`](frontend/README.md) for the frontend toolchain.

## Build and test

The quickest way to start is the dev container: open the repository in a GitHub Codespace, or in VS Code with the Dev
Containers extension, and [.devcontainer/devcontainer.json](.devcontainer/devcontainer.json) installs PowerShell 7, the
.NET SDK and runtimes, the local tools, the NuGet packages, the Node.js and pnpm that the frontend pins and the
frontend's packages; [CONTRIBUTING.md](CONTRIBUTING.md) says what to install without the container.

[`build/dod.ps1`](build/dod.ps1) is the **Definition of Done** — one entrypoint that CI and developers both run, so a
green run means the same thing in both places. It prints `Definition of Done: PASSED` as its final line.

```pwsh
./build/dod.ps1                                               # full gate: format check, build + pack, EF model drift, OpenAPI document, tests + coverage
./build/dod.ps1 -Fast -Affected                               # pre-push gate: parallel builds, skips coverage + packing, runs only affected tests
./build/dod.ps1 -Fast -Filter 'FullyQualifiedName~MyTests'    # inner loop: only the matching tests
```

Test results land in `artifacts/test-results/` and the merged coverage report in `artifacts/coverage/` (open
`index.html`). In CI, each run's summary page shows the stage timings, test results, and coverage, failed tests are
annotated in place, and coverage history and pull-request diff coverage live on
[Codecov](https://codecov.io/gh/NCodeGroup/identity) ([ADR-1143](docs/decisions/1143-ci-presents-test-results-and-hand-written-code-coverage-through-job-summaries-annotations-and-codecov.md)).

[`CONTRIBUTING.md`](CONTRIBUTING.md) has the full workflow. Work lands on the single `main` trunk
([project-template ADR-0004](docs/decisions/project-template/0004-trunk-based-development-on-the-default-branch.md)),
every plan that ships is a release tagged on it, and from the first stable release shipped versions are serviced from
`release/vX.Y` lines beside it
([ADR-1302](docs/decisions/1302-the-main-branch-is-the-trunk-each-shipped-plan-is-a-release-tagged-on-it-release-lines-service-stable-versions-and-packages-use-trusted-publishing.md)).

## Documentation

| Document                                                       | What it is                                                                                                                               |
| -------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------- |
| [`docs/capabilities/`](docs/capabilities/README.md)            | What the product promises and why it's built that way: an overview first, then the architecture                                          |
| [`docs/decisions/`](docs/decisions/)                           | Architecture Decision Records — the reasoning behind every non-obvious decision                                                          |
| [GitHub issues](https://github.com/NCodeGroup/identity/issues) | The single source of truth for known pending work                                                                                        |
| [`CHANGELOG.md`](CHANGELOG.md)                                 | What the family does until its first stable release, then each release's changes                                                         |
| [`CONTRIBUTING.md`](CONTRIBUTING.md)                           | Build, conventions, and the change workflow                                                                                              |
| [`GOVERNANCE.md`](GOVERNANCE.md)                               | Ownership, versioning, releases, and publishing                                                                                          |
| [`CODE_OF_CONDUCT.md`](CODE_OF_CONDUCT.md)                     | How everyone taking part treats each other, and where to report a problem                                                                |
| [`docs/replies.md`](docs/replies.md)                           | The replies the maintainers post to people outside the project                                                                           |
| [`ROADMAP.md`](ROADMAP.md)                                     | Where the family is going over the next year                                                                                             |
| [`SECURITY.md`](SECURITY.md)                                   | How to report a vulnerability                                                                                                            |
| [`brand/`](brand/README.md)                                    | The logo kit, vendored from an NCodeGroup/brand release: the `{id}` mark as SVG masters and as the PNG and ICO files each platform takes |

## References

The specifications this family implements, grouped by area.

### OpenID Connect

| Specification                                                                                                     | Purpose                                            |
| ----------------------------------------------------------------------------------------------------------------- | -------------------------------------------------- |
| [OpenID Connect Core 1.0](https://openid.net/specs/openid-connect-core-1_0.html)                                   | Identity layer on OAuth 2.0: flows, ID tokens, UserInfo |
| [Discovery 1.0](https://openid.net/specs/openid-connect-discovery-1_0.html)                                        | Provider metadata and issuer discovery             |
| [Dynamic Registration 1.0](https://openid.net/specs/openid-connect-registration-1_0.html)                          | Client registration over the protocol              |
| [RP-Initiated Logout 1.0](https://openid.net/specs/openid-connect-rpinitiated-1_0.html)                            | Relying-party initiated end-session                |
| [Session Management 1.0](https://openid.net/specs/openid-connect-session-1_0.html)                                 | Session state and change notification (opt-in)     |
| [Front-Channel Logout 1.0](https://openid.net/specs/openid-connect-frontchannel-1_0.html)                          | Browser-based logout propagation (opt-in)          |
| [Back-Channel Logout 1.0](https://openid.net/specs/openid-connect-backchannel-1_0.html)                            | Server-to-server logout propagation                |
| [CIBA Core 1.0](https://openid.net/specs/openid-client-initiated-backchannel-authentication-core-1_0.html)         | Decoupled authentication without a browser redirect |
| [FAPI 2.0 Security Profile](https://openid.net/specs/fapi-security-profile-2_0-final.html)                         | Financial-grade hardening applied as a settings ceiling |

### OAuth 2.x core

| RFC                                                        | Purpose                           |
| ---------------------------------------------------------- | --------------------------------- |
| [RFC 6749](https://datatracker.ietf.org/doc/html/rfc6749)  | The OAuth 2.0 Authorization Framework |
| [RFC 6750](https://datatracker.ietf.org/doc/html/rfc6750)  | Bearer token usage                |
| [RFC 7009](https://datatracker.ietf.org/doc/html/rfc7009)  | Token revocation                  |
| [RFC 7662](https://datatracker.ietf.org/doc/html/rfc7662)  | Token introspection               |
| [RFC 8414](https://datatracker.ietf.org/doc/html/rfc8414)  | Authorization server metadata     |
| [RFC 9068](https://datatracker.ietf.org/doc/html/rfc9068)  | JWT profile for access tokens     |
| [RFC 9700](https://datatracker.ietf.org/doc/html/rfc9700)  | OAuth 2.0 Security Best Current Practice |
| [RFC 9701](https://datatracker.ietf.org/doc/html/rfc9701)  | JWT response for token introspection |

### JOSE — signing, encryption, keys

| RFC                                                        | Purpose                      |
| ---------------------------------------------------------- | ---------------------------- |
| [RFC 7515](https://datatracker.ietf.org/doc/html/rfc7515)  | JSON Web Signature (JWS)     |
| [RFC 7516](https://datatracker.ietf.org/doc/html/rfc7516)  | JSON Web Encryption (JWE)    |
| [RFC 7517](https://datatracker.ietf.org/doc/html/rfc7517)  | JSON Web Key (JWK)           |
| [RFC 7518](https://datatracker.ietf.org/doc/html/rfc7518)  | JSON Web Algorithms (JWA)    |
| [RFC 7519](https://datatracker.ietf.org/doc/html/rfc7519)  | JSON Web Token (JWT)         |
| [RFC 7638](https://datatracker.ietf.org/doc/html/rfc7638)  | JWK thumbprint               |

### Client authentication and registration

| RFC                                                        | Purpose                                        |
| ---------------------------------------------------------- | ---------------------------------------------- |
| [RFC 7521](https://datatracker.ietf.org/doc/html/rfc7521)  | Assertion framework for client authentication  |
| [RFC 7523](https://datatracker.ietf.org/doc/html/rfc7523)  | JWT client authentication (`private_key_jwt`)  |
| [RFC 7591](https://datatracker.ietf.org/doc/html/rfc7591)  | Dynamic client registration                    |
| [RFC 7592](https://datatracker.ietf.org/doc/html/rfc7592)  | Dynamic client registration management         |
| [RFC 8705](https://datatracker.ietf.org/doc/html/rfc8705)  | Mutual-TLS client authentication and certificate-bound tokens |

### Flows and token hardening

| RFC                                                        | Purpose                                   |
| ---------------------------------------------------------- | ----------------------------------------- |
| [RFC 7636](https://datatracker.ietf.org/doc/html/rfc7636)  | PKCE                                      |
| [RFC 8628](https://datatracker.ietf.org/doc/html/rfc8628)  | Device authorization grant                |
| [RFC 8693](https://datatracker.ietf.org/doc/html/rfc8693)  | Token exchange                            |
| [RFC 8707](https://datatracker.ietf.org/doc/html/rfc8707)  | Resource indicators                       |
| [RFC 9126](https://datatracker.ietf.org/doc/html/rfc9126)  | Pushed authorization requests (PAR)       |
| [RFC 9449](https://datatracker.ietf.org/doc/html/rfc9449)  | DPoP — sender-constrained tokens          |

## License

[Apache License 2.0](LICENSE.txt).

[rfc 7591]: https://datatracker.ietf.org/doc/html/rfc7591
[rfc 7592]: https://datatracker.ietf.org/doc/html/rfc7592
[rfc 8628]: https://datatracker.ietf.org/doc/html/rfc8628
[rfc 8693]: https://datatracker.ietf.org/doc/html/rfc8693
[rfc 8705]: https://datatracker.ietf.org/doc/html/rfc8705
[rfc 8707]: https://datatracker.ietf.org/doc/html/rfc8707
[rfc 9126]: https://datatracker.ietf.org/doc/html/rfc9126
[rfc 9449]: https://datatracker.ietf.org/doc/html/rfc9449
[rfc 9700]: https://datatracker.ietf.org/doc/html/rfc9700
