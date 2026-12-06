# Architecture Decision Records

This directory records the **architecturally significant decisions** made for the
**NCode.Identity** library family and for the hosted platform's infrastructure in
[`NCodeGroup/identity-platform`](https://github.com/NCodeGroup/identity-platform), using lightweight
[Architecture Decision Records (ADRs)](https://adr.github.io/).
The private `NCodeGroup/identity-cloud` keeps its own decisions, and a decision about a public contract it relies on is
recorded here ([ADR-1502](./1502-code-a-self-hoster-could-use-is-public-and-identity-holds-the-products-and-platforms-decisions.md)).

An ADR captures a single decision as it holds in the code: the context that forces it, the decision itself, the
options weighed and the consequences. When a decision changes, its record is rewritten in place, and git history
keeps what it said before; no record here supersedes, amends or overrides another, and each relates only to the
project template's records
([ADR-1508](./1508-a-decision-record-is-rewritten-when-its-decision-changes-and-relates-only-to-template-records.md)).

An ADR records a decision **we** made; it is **not** a source of external authority. Where an
authoritative standard governs — the OpenID Foundation specifications, the IETF OAuth/OIDC RFCs and
the Security BCP ([RFC 9700](https://datatracker.ietf.org/doc/html/rfc9700)), and the OpenID
Foundation conformance suite's pass/warn verdicts — **that external guidance is the authority**, and
an ADR exists to record how we _apply_ it, not to override it. A self-authored ADR must never be
cited as justification to deviate from current authoritative best practice: when an ADR and the
authoritative guidance conflict, re-evaluate and **rewrite the ADR to align with the standard**
rather than treating the ADR as having settled the question. This is a direct corollary of the
greenfield posture ([ADR-1025](./1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)) — our own
docs, code, and ADRs are point-in-time artifacts that may be wrong and are subordinate to the
standards.

## Conventions

- Files are named `NNNN-title-in-kebab-case.md`, where `NNNN` is a four-digit, monotonically increasing number from
  `1000`. Numbers below 1000 are the project template's, in [`project-template/`](./project-template/README.md)
  ([project-template ADR-0012](./project-template/0012-the-templates-records-are-numbered-below-1000-a-projects-from-1000.md)),
  so a bare ADR number names one record across both folders. Take the next number above the highest ADR on a freshly
  fetched `origin/main` and any a change in flight elsewhere has claimed; re-check it when you rebase, and renumber
  yours (file name, title, index row, and links) if it was taken in the meantime. The `adr index` stage of
  `./build/dod.ps1` (`build/adr-index.ps1`) fails when a file is numbered below 1000, when two files share a number,
  when the index misses a file or links a missing one, or when a row's number is not its file's, so a collision that
  slips past a textual merge still fails the merge queue. It also fails when a tracked file names a `NNNN-<slug>.md`
  record that is in neither this folder nor `project-template/`, or points a `docs/decisions/0NNN` path at this
  folder, so a link that a rename or renumber breaks fails the gate too. It also fails when a tracked file
  cites an ADR number that names no record in this folder (the project template's own files, which cite sample numbers,
  are exempt), and when a family record carries a Status other than Accepted or Proposed, a header line other than
  Status, Date, Deciders, Refines, Supersedes and Conflicts with, or a relation line that names a family record.
- Start a new ADR by copying [`0000-template.md`](./0000-template.md).
- **Status** is `Proposed` or `Accepted`, with nothing after it. A record that builds on one of the project template's
  decisions says so on a metadata line under `**Deciders:**` (see [The template's decisions](#the-templates-decisions));
  a record has no other metadata lines, and cites another record here only in its text, where that record holds a rule
  this one relies on.
- When two records come to decide one thing, they become one record that keeps the more-cited number; the other number
  is retired, never taken again, and every citation of it names the record that holds its decision.
- Keep ADRs short, concrete, and link to real code so future readers can verify the decision
  against the current source.
- Write each ADR as a **timeless, present-tense record** of the decision and its rationale — never a
  narrative of the development process. Avoid development-timeline language (_"shipped"_, _"reversed
  before release"_, _"the first cut"_, _"we built"_, _"now/originally/today"_): describe what the
  decision **is** and why, so the record reads the same a year later. A changed decision is a rewrite of its record,
  which reads as if the decision had always been so.

## The template's decisions

The project template's general decisions are in [`project-template/`](./project-template/README.md); template updates
replace that folder. They are the source of truth for every rule they cover: cite one as `project-template ADR-NNNN`,
linking `project-template/NNNN-<slug>.md`. A record here never restates one. When it adds NCode.Identity-specific
decisions to one, it says `- **Refines:** project-template ADR-NNNN`, and where the two differ the template's holds.
When it contradicts one, it says `- **Conflicts with:** project-template ADR-NNNN` with the issue that tracks bringing
the two into line; until then the record describes what the code does. These three lines are the only relations a
record here carries. To decide otherwise for good, write a record
that says `- **Supersedes:** project-template ADR-NNNN` and list the override in [`AGENTS.md`](../../AGENTS.md).

A record of another NCode repository is cited as `<owner>/<repo> ADR-NNNN` and linked at a release tag on the same line,
so the citation names one record and the link one version of it. `build/adr-index.ps1` checks only this repository's
records, and reads a citation with no such link as one of them.

## Index

The records are grouped by area; within an area they are in number order.

### Engineering, build and repository

| ADR | Title | Status |
| --- | --- | --- |
| [1001](./1001-behavior-is-a-service-a-strategy-collection-or-a-mediator-seam-chosen-by-one-ladder.md) | Behavior is a service, a strategy collection or a mediator seam, chosen by one ladder | Accepted |
| [1003](./1003-the-family-versions-in-lockstep-from-one-version-json-and-ships-source-linked-symbol-packages.md) | The family versions in lockstep from one version.json and ships source-linked symbol packages | Accepted |
| [1012](./1012-concurrency-tokens-are-interceptor-managed-and-a-lost-race-surfaces-as-a-store-neutral-exception.md) | Concurrency tokens are interceptor-managed, and a lost race surfaces as a store-neutral exception | Accepted |
| [1025](./1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md) | The family is greenfield and pre-release, tracks its public API, and models Auth0-parity-plus | Accepted |
| [1052](./1052-entity-framework-persistence-is-a-reusable-framework-that-domain-slices-plug-into.md) | Entity Framework persistence is a reusable framework that domain slices plug into | Accepted |
| [1069](./1069-di-registration-proves-every-prerequisite-at-compile-time-through-marker-builders.md) | DI registration proves every prerequisite at compile time through marker builders | Accepted |
| [1080](./1080-filtered-reads-are-intent-named-store-methods-and-growing-criteria-are-init-only-dtos.md) | Filtered reads are intent-named store methods, and growing criteria are init-only DTOs | Accepted |
| [1127](./1127-every-project-builds-with-zero-warnings-and-the-familys-own-banned-apis-bind-shipping-code.md) | Every project builds with zero warnings, and the family's own banned APIs bind shipping code | Accepted |
| [1137](./1137-configuration-binds-strictly-and-every-option-timer-period-and-retention-is-validated-at-startup.md) | Configuration binds strictly, and every option, timer period and retention is validated at startup | Accepted |
| [1143](./1143-ci-presents-test-results-and-hand-written-code-coverage-through-job-summaries-annotations-and-codecov.md) | CI presents test results and hand-written-code coverage through job summaries, annotations and Codecov | Accepted |
| [1150](./1150-vocabularies-are-open-unless-provably-closed.md) | Vocabularies are open unless provably closed | Accepted |
| [1170](./1170-agent-work-is-planned-on-claude-opus-and-executed-step-by-step-on-claude-sonnet.md) | Agent work is planned on Claude Opus and executed step by step on Claude Sonnet | Accepted |
| [1190](./1190-hashing-names-the-framework-algorithm-and-binary-encodings-are-registered-strategies.md) | Hashing names the framework algorithm, and binary encodings are registered strategies | Accepted |
| [1197](./1197-telemetry-has-one-owner-per-signal-bounded-attributes-and-spans-that-mirror-their-histograms.md) | Telemetry has one owner per signal, bounded attributes, and spans that mirror their histograms | Accepted |
| [1261](./1261-the-main-branch-takes-only-reviewed-pull-requests-squash-merged-by-the-merge-queue-past-required-checks.md) | The main branch takes only reviewed pull requests, squash-merged by the merge queue past required checks | Accepted |
| [1262](./1262-minimal-api-request-delegates-are-generated-at-compile-time.md) | Minimal-API request delegates are generated at compile time | Accepted |
| [1263](./1263-branches-and-pull-requests-run-an-affected-gate-and-the-merge-queue-runs-the-full-gate.md) | Branches and pull requests run an affected gate, and the merge queue runs the full gate | Accepted |
| [1266](./1266-binary-data-uses-bufferfactory-rentals-with-explicit-sensitivity-and-text-only-strict-encodings.md) | Binary data uses BufferFactory rentals with explicit sensitivity, and text only strict encodings | Accepted |
| [1302](./1302-the-main-branch-is-the-trunk-each-shipped-plan-is-a-release-tagged-on-it-release-lines-service-stable-versions-and-packages-use-trusted-publishing.md) | The main branch is the trunk, each shipped plan is a release tagged on it, release lines service stable versions, and packages use trusted publishing | Accepted |
| [1306](./1306-pending-work-is-tracked-as-github-issues-linked-by-address-in-repository-files.md) | Pending work is tracked as GitHub issues, linked by address in repository files | Accepted |
| [1309](./1309-c-files-carry-a-two-line-spdx-header-that-the-build-checks.md) | C# files carry a two-line SPDX header that the build checks | Accepted |
| [1385](./1385-no-shipping-package-replaces-its-consumers-logging-generator-or-carries-microsoft-extensions-http-resilience.md) | No shipping package replaces its consumers' logging generator or carries Microsoft.Extensions.Http.Resilience | Accepted |
| [1386](./1386-primitives-are-benchmarked-in-a-project-the-build-compiles-and-nothing-runs.md) | Primitives are benchmarked in a project the build compiles and nothing runs | Accepted |
| [1428](./1428-a-package-translates-the-exceptions-it-owns-into-protocol-errors-through-registered-translators.md) | A package translates the exceptions it owns into protocol errors through registered translators | Accepted |
| [1486](./1486-the-repositorys-own-analyzer-project-fails-the-build-on-a-field-an-auto-property-could-replace.md) | The repository's own analyzer project fails the build on a field an auto-property could replace | Accepted |
| [1493](./1493-global-json-requires-the-newest-net-sdk-release-past-the-cooldown.md) | global.json requires the newest .NET SDK release past the cooldown | Accepted |
| [1496](./1496-an-analyzer-reports-an-own-async-method-that-returns-task-or-lacks-a-trailing-cancellation-token.md) | An analyzer reports an own async method that returns Task or lacks a trailing cancellation token | Accepted |
| [1500](./1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md) | Every package names one capability under the NCode.Identity prefix, as an abstractions and implementation pair | Accepted |
| [1501](./1501-a-projects-top-level-folder-and-name-say-whether-it-ships-and-what-it-is.md) | A project's top-level folder and name say whether it ships and what it is | Accepted |
| [1502](./1502-code-a-self-hoster-could-use-is-public-and-identity-holds-the-products-and-platforms-decisions.md) | Code a self-hoster could use is public, and identity holds the product's and platform's decisions | Accepted |
| [1503](./1503-http-logging-writes-a-body-only-for-an-endpoint-that-opts-in-and-never-for-one-that-carries-credentials.md) | HTTP logging writes a body only for an endpoint that opts in, and never for one that carries credentials | Accepted |
| [1508](./1508-a-decision-record-is-rewritten-when-its-decision-changes-and-relates-only-to-template-records.md) | A decision record is rewritten when its decision changes and relates only to template records | Accepted |
| [1515](./1515-doc-comments-fill-their-lines-to-120-columns-and-the-definition-of-done-checks-the-paragraphs-a-change-touches.md) | Doc comments fill their lines to 120 columns, and the Definition of Done checks the paragraphs a change touches | Accepted |
| [1538](./1538-the-jose-stack-is-the-ncode-jose-product-and-its-packages-are-named-for-the-specifications-they-implement.md) | The JOSE stack is the NCode.Jose product, and its packages are named for the specifications they implement | Accepted |
| [1541](./1541-the-registration-builder-is-ncode-registration-a-standalone-package-in-a-repository-of-its-own.md) | The registration builder is NCode.Registration, a standalone package in a repository of its own | Accepted |
| [1544](./1544-the-ncode-jose-packages-reference-only-each-other-and-an-allowed-set-of-packages-and-the-build-enforces-it.md) | The NCode.Jose packages reference only each other and an allowed set of packages, and the build enforces it | Accepted |
| [1545](./1545-the-ncode-jose-packages-carry-the-familys-version-until-they-move-to-their-own-repository.md) | The NCode.Jose packages carry the family's version until they move to their own repository | Accepted |
| [1546](./1546-a-record-that-decides-only-ncode-joses-code-moves-with-it-and-keeps-its-number.md) | A record that decides only NCode.Jose's code moves with it and keeps its number | Accepted |
| [1547](./1547-every-shipping-package-references-jetbrains-annotations-privately-and-the-build-enforces-it.md) | Every shipping package references JetBrains.Annotations privately, and the build enforces it | Accepted |

### Deployment and local development

| ADR | Title | Status |
| --- | --- | --- |
| [1071](./1071-the-aspire-apphost-runs-the-local-stack-in-health-gated-order-after-checking-the-frontend-toolchain.md) | The Aspire AppHost runs the local stack in health-gated order after checking the frontend toolchain | Accepted |
| [1073](./1073-one-postgresql-database-holds-the-hosts-schema-and-key-ring-migrated-by-a-worker-and-drift-checked.md) | One PostgreSQL database holds the host's schema and key ring, migrated by a worker and drift-checked | Accepted |
| [1132](./1132-platform-infrastructure-code-is-public-on-github-and-its-state-and-backups-live-in-aws.md) | Platform infrastructure code is public on GitHub, and its state and backups live in AWS | Accepted |
| [1133](./1133-the-hosted-platform-runs-only-the-published-artifacts-it-offers-self-hosters.md) | The hosted platform runs only the published artifacts it offers self-hosters | Accepted |
| [1134](./1134-the-platform-and-the-host-follow-written-cloud-native-operating-principles.md) | The platform and the host follow written cloud-native operating principles | Accepted |
| [1135](./1135-platform-resources-carry-one-stable-tag-set-and-provenance-comes-from-attestations-and-audit-logs.md) | Platform resources carry one stable tag set, and provenance comes from attestations and audit logs | Accepted |
| [1180](./1180-each-host-contexts-migrations-run-before-the-rollout-and-only-expand-the-schema.md) | Each host context's migrations run before the rollout and only expand the schema | Accepted |
| [1247](./1247-the-platform-master-key-protects-the-data-protection-ring-and-an-unreadable-key-stops-the-host.md) | The platform master key protects the Data Protection ring, and an unreadable key stops the host | Accepted |
| [1248](./1248-the-host-console-and-directory-images-are-chiseled-non-root-multi-arch-digest-pinned-and-log-one-line-json.md) | The host, console and directory images are chiseled, non-root, multi-arch, digest-pinned and log one-line JSON | Accepted |
| [1370](./1370-a-host-runs-the-deployment-posture-unless-configured-for-local-development-and-always-names-its-root-key-provider.md) | A host runs the deployment posture unless configured for local development, and always names its root key provider | Accepted |
| [1430](./1430-end-to-end-suites-run-the-bff-and-the-hosts-built-pages-in-real-browsers-in-their-own-gate.md) | End-to-end suites run the BFF and the hosts' built pages in real browsers in their own gate | Accepted |
| [1456](./1456-the-hosts-map-their-health-probes-through-one-general-helper.md) | The hosts map their health probes through one general helper | Accepted |
| [1458](./1458-the-host-chart-deploys-the-server-and-an-opt-in-management-console-and-refuses-unsafe-releases.md) | The host chart deploys the server and an opt-in management console and refuses unsafe releases | Accepted |
| [1485](./1485-the-host-chart-enables-server-kms-vendors-and-holds-console-key-rings-under-the-consoles-identity.md) | The host chart enables server KMS vendors and holds console key rings under the console's identity | Accepted |
| [1495](./1495-the-hosted-platform-runs-customer-environments-as-tenants-on-production-under-the-ncodeid-net-platform-domain.md) | The hosted platform runs customer environments as tenants on production under the ncodeid.net platform domain | Accepted |
| [1499](./1499-the-host-accepts-only-tls-1-2-and-1-3-with-aead-cipher-suites.md) | The host accepts only TLS 1.2 and 1.3 with AEAD cipher suites | Accepted |
| [1504](./1504-the-hosts-serve-https-only-and-verify-their-certificate-at-startup.md) | The hosts serve HTTPS only and verify their certificate at startup | Accepted |
| [1505](./1505-every-release-publishes-the-host-console-and-directory-images-the-charts-and-the-openapi-document-at-its-version.md) | Every release publishes the host, console and directory images, the charts and the OpenAPI document at its version | Accepted |
| [1506](./1506-the-ingress-controller-holds-a-client-certificate-the-pods-can-require-and-never-read-as-an-end-clients.md) | The ingress controller holds a client certificate the pods can require and never read as an end client's | Accepted |
| [1507](./1507-the-host-chart-routes-to-its-https-only-pods-through-gateway-api-a-traefik-ingress-or-the-operators-own-ingress.md) | The host chart routes to its HTTPS-only pods through Gateway API, a Traefik Ingress or the operator's own ingress | Accepted |
| [1509](./1509-the-host-chart-passes-a-postgres-operators-secret-as-the-connections-parts-and-the-host-assembles-the-npgsql-connection.md) | The host chart passes a Postgres operator's Secret as the connection's parts, and the host assembles the Npgsql connection | Accepted |
| [1510](./1510-the-host-chart-passes-a-valkey-servers-address-and-password-as-parts-and-the-adapter-assembles-the-connection.md) | The host chart passes a Valkey server's address and password as parts, and the adapter assembles the connection | Accepted |
| [1511](./1511-the-hosts-send-no-server-header.md) | The hosts send no Server header | Accepted |
| [1512](./1512-an-instance-is-set-up-once-through-a-one-time-setup-token-that-creates-a-root-global-administrator.md) | An instance is set up once through a one-time setup token that creates a root global administrator | Accepted |
| [1521](./1521-the-hosted-platform-runs-production-on-akamai-lke-in-washington-dc-and-its-lab-on-oci-oke-basic-in-phoenix.md) | The hosted platform runs production on Akamai LKE in Washington, DC, and its lab on OCI OKE Basic in Phoenix | Accepted |
| [1524](./1524-a-dedicated-cells-capacity-rating-is-measured-by-the-repositorys-k6-test-on-dedicated-cpu-nodes.md) | A dedicated cell's capacity rating is measured by the repository's k6 test on dedicated-CPU nodes | Accepted |
| [1525](./1525-each-cluster-and-cell-keeps-its-metrics-within-a-series-budget-on-grafana-cloud-free-then-pro.md) | Each cluster and cell keeps its metrics within a series budget, on Grafana Cloud Free and then Pro | Accepted |
| [1526](./1526-the-platforms-cluster-secrets-reach-each-cluster-from-aws-parameter-store-through-external-secrets-operator.md) | The platform's cluster secrets reach each cluster from AWS Parameter Store through External Secrets Operator | Accepted |
| [1527](./1527-the-hosted-platform-keeps-audit-records-for-90-days-and-a-customer-exports-them-through-the-management-api.md) | The hosted platform keeps audit records for 90 days, and a customer exports them through the management API | Accepted |
| [1528](./1528-the-hosted-platform-sends-its-mail-through-amazon-ses-in-each-cells-region-from-mail-ncodeid-net.md) | The hosted platform sends its mail through Amazon SES in each cell's region from mail.ncodeid.net | Accepted |
| [1529](./1529-the-hosted-platforms-terms-dpa-and-privacy-policy-are-public-documents-built-on-common-papers-standard-terms.md) | The hosted platform's terms, DPA and privacy policy are public documents built on Common Paper's standard terms | Accepted |
| [1530](./1530-cells-on-aws-run-on-eks-from-the-published-chart-across-three-zones-with-spot-above-an-on-demand-floor.md) | Cells on AWS run on EKS from the published chart, across three zones, with spot above an on-demand floor | Accepted |
| [1531](./1531-the-clusters-that-host-paid-cells-are-standard-lke-clusters-with-the-ha-control-plane-and-at-most-15-cells.md) | The clusters that host paid cells are standard LKE clusters with the HA control plane and at most 15 cells | Accepted |

### Settings

| ADR | Title | Status |
| --- | --- | --- |
| [1010](./1010-settings-merge-as-ceilings-and-floors-unset-lists-restrict-nothing-and-a-secure-baseline-supplies-defaults.md) | Settings merge as ceilings and floors, unset lists restrict nothing, and a secure baseline supplies defaults | Accepted |
| [1139](./1139-setting-names-are-a-closed-vocabulary-changed-outright-and-settings-the-server-cannot-honor-fail-loudly.md) | Setting names are a closed vocabulary changed outright, and settings the server cannot honor fail loudly | Accepted |
| [1140](./1140-setting-values-are-validated-against-their-domain-not-only-their-type.md) | Setting values are validated against their domain, not only their type | Accepted |
| [1148](./1148-a-scope-selects-security-profiles-that-accumulate-down-the-cascade-as-ceilings-defaults-and-requirements.md) | A scope selects security profiles that accumulate down the cascade as ceilings, defaults and requirements | Accepted |
| [1149](./1149-settings-declare-the-scopes-they-apply-to-and-the-scopes-are-a-registered-cascade.md) | Settings declare the scopes they apply to, and the scopes are a registered cascade | Accepted |
| [1202](./1202-fapi-1-0-advanced-is-a-registered-profile-and-only-a-request-objects-parameters-count.md) | FAPI 1.0 Advanced is a registered profile, and only a request object's parameters count | Accepted |
| [1204](./1204-a-scopes-effective-settings-are-resolved-by-one-service-and-previewed-through-the-management-api.md) | A scope's effective settings are resolved by one service and previewed through the management API | Accepted |
| [1206](./1206-a-clients-settings-are-checked-by-registered-coherence-rules-wherever-they-are-written-or-bounded.md) | A client's settings are checked by registered coherence rules wherever they are written or bounded | Accepted |
| [1245](./1245-management-requests-list-incoherent-clients-name-unreadable-stored-settings-and-let-a-write-repair-them.md) | Management requests list incoherent clients, name unreadable stored settings, and let a write repair them | Accepted |
| [1289](./1289-a-tenant-declares-its-environment-type-which-selects-its-guardrails.md) | A tenant declares its environment type, which selects its guardrails | Accepted |
| [1412](./1412-a-settings-change-reaches-every-replica-at-once-and-is-reconciled-per-team-against-what-changed.md) | A settings change reaches every replica at once and is reconciled per team against what changed | Accepted |
| [1416](./1416-a-replica-that-may-have-missed-announcements-evicts-only-teams-and-tenants-whose-row-changed.md) | A replica that may have missed announcements evicts only teams and tenants whose row changed | Accepted |
| [1418](./1418-limits-are-set-by-the-authority-above-their-scope-and-readers-learn-which-they-may-change.md) | Limits are set by the authority above their scope, and readers learn which they may change | Accepted |

### Tenancy, persistence and replicas

| ADR | Title | Status |
| --- | --- | --- |
| [1018](./1018-tenant-selection-is-shared-and-tenant-bound-rows-are-scoped-at-the-persistence-layer.md) | Tenant selection is shared and tenant-bound rows are scoped at the persistence layer | Accepted |
| [1036](./1036-one-factory-materializes-every-openid-context-for-a-request-an-addressed-tenant-or-a-job.md) | One factory materializes every OpenID context, for a request, an addressed tenant or a job | Accepted |
| [1053](./1053-a-host-configured-behavioral-hook-is-declared-on-the-openid-environment-and-combined-with-tenant-data.md) | A host-configured behavioral hook is declared on the OpenID environment and combined with tenant data | Accepted |
| [1160](./1160-a-tenant-is-named-by-its-creator-validated-by-its-strategy-and-never-reissued.md) | A tenant is named by its creator, validated by its strategy, and never reissued | Accepted |
| [1164](./1164-replicas-share-expiring-keys-values-and-indexes-through-ports-with-in-process-and-valkey-adapters.md) | Replicas share expiring keys, values and indexes through ports with in-process and Valkey adapters | Accepted |
| [1165](./1165-a-tenants-stored-issuer-is-its-single-origin-and-its-mtls-alias-a-routed-second-host.md) | A tenant's stored issuer is its single origin, and its mTLS alias a routed second host | Accepted |
| [1166](./1166-a-tenant-is-created-and-seeded-through-one-provisioning-pipeline-under-every-strategy.md) | A tenant is created and seeded through one provisioning pipeline under every strategy | Accepted |
| [1198](./1198-a-daily-quota-counts-a-utc-day-and-a-tier-may-admit-a-bounded-billed-overage.md) | A daily quota counts a UTC day and a tier may admit a bounded billed overage | Accepted |
| [1199](./1199-tenant-usage-is-a-daily-ledger-that-replicas-add-to-once-and-prune-in-batches.md) | Tenant usage is a daily ledger that replicas add to once and prune in batches | Accepted |
| [1205](./1205-replicas-announce-changes-to-each-other-through-a-best-effort-broadcast-port.md) | Replicas announce changes to each other through a best-effort broadcast port | Accepted |
| [1242](./1242-deferred-work-runs-through-a-replaceable-job-dispatch-port-with-a-concurrent-in-process-default.md) | Deferred work runs through a replaceable job-dispatch port with a concurrent in-process default | Accepted |
| [1246](./1246-rate-limits-are-registered-descriptors-counted-in-a-shared-expiring-counter-set.md) | Rate limits are registered descriptors counted in a shared expiring counter set | Accepted |
| [1351](./1351-work-that-follows-a-committed-change-runs-on-its-own-bounded-token.md) | Work that follows a committed change runs on its own bounded token | Accepted |
| [1411](./1411-a-platform-is-a-global-directory-over-independent-cells-and-a-cells-tenants-share-one-database.md) | A platform is a global directory over independent cells, and a cell's tenants share one database | Accepted |
| [1425](./1425-a-team-promotes-one-tenants-configuration-to-another-and-environment-bound-values-stay.md) | A team promotes one tenant's configuration to another, and environment-bound values stay | Accepted |
| [1426](./1426-a-team-can-nest-beneath-a-parent-team-and-its-subtree-is-walked-depth-first.md) | A team can nest beneath a parent team, and its subtree is walked depth first | Accepted |
| [1514](./1514-a-tenant-moves-between-cells-of-one-region-through-an-encrypted-export-and-import.md) | A tenant moves between cells of one region through an encrypted export and import | Accepted |
| [1517](./1517-internal-surrogate-keys-are-uuidv7-minted-in-process-behind-one-seam-and-never-reach-a-caller.md) | Internal surrogate keys are UUIDv7 minted in-process behind one seam, and never reach a caller | Accepted |
| [1518](./1518-a-long-lived-openid-object-owns-a-concurrent-property-bag-and-an-operation-layers-a-child-over-its-owners.md) | A long-lived OpenID object owns a concurrent property bag, and an operation layers a child over its owner's | Accepted |
| [1519](./1519-every-microsoft-extensions-aspnet-core-and-ef-core-package-is-on-the-target-frameworks-release-band.md) | Every Microsoft.Extensions, ASP.NET Core and EF Core package is on the target framework's release band | Accepted |
| [1520](./1520-a-caller-is-authenticated-before-its-request-body-is-read.md) | A caller is authenticated before its request body is read | Accepted |
| [1522](./1522-an-analyzer-fails-the-build-on-a-call-await-or-object-creation-nested-in-another-calls-arguments.md) | An analyzer fails the build on a call, await or object creation nested in another call's arguments | Accepted |
| [1523](./1523-a-replica-sheds-a-tenants-protocol-requests-once-its-in-flight-requests-fill-the-tenants-share-of-its-capacity.md) | A replica sheds a tenant's protocol requests once its in-flight requests fill the tenant's share of its capacity | Accepted |

### Management API

| ADR | Title | Status |
| --- | --- | --- |
| [1014](./1014-management-resources-carry-opaque-server-identifiers-and-list-one-keyset-page-at-a-time.md) | Management resources carry opaque server identifiers and list one keyset page at a time | Accepted |
| [1020](./1020-a-tenants-grants-are-listed-inspected-and-revoked-by-opaque-identifier-never-by-their-key.md) | A tenant's grants are listed, inspected and revoked by opaque identifier, never by their key | Accepted |
| [1044](./1044-the-management-api-authenticates-its-own-access-tokens-and-a-configured-client-bootstraps-the-first-globaladmin.md) | The management API authenticates its own access tokens and a configured client bootstraps the first GlobalAdmin | Accepted |
| [1067](./1067-secret-key-types-form-one-catalog-and-authenticated-management-callers-discover-the-deployments-capabilities.md) | Secret key types form one catalog, and authenticated management callers discover the deployment's capabilities | Accepted |
| [1086](./1086-endpoints-compose-as-a-declarative-group-tree-and-a-protocol-endpoint-is-a-thin-mediator-driven-provider.md) | Endpoints compose as a declarative group tree, and a protocol endpoint is a thin mediator-driven provider | Accepted |
| [1191](./1191-a-management-request-is-authenticated-by-the-control-plane-tenant-and-scoped-by-its-routes-tenant.md) | A management request is authenticated by the control-plane tenant and scoped by its route's tenant | Accepted |
| [1257](./1257-the-management-console-addresses-every-owners-secrets-settings-and-roles-through-one-owner-value.md) | The management console addresses every owner's secrets, settings and roles through one owner value | Accepted |
| [1417](./1417-management-authority-is-a-role-assignment-at-a-node-of-the-platform-team-and-tenant-hierarchy.md) | Management authority is a role assignment at a node of the platform, team and tenant hierarchy | Accepted |
| [1424](./1424-a-management-route-authorizes-at-the-node-it-names-before-it-reads-through-replaceable-validators.md) | A management route authorizes at the node it names before it reads, through replaceable validators | Accepted |
| [1465](./1465-role-lists-share-one-audited-grant-and-revoke-flow-and-a-caller-discovers-its-own-assignments.md) | Role lists share one audited grant and revoke flow, and a caller discovers its own assignments | Accepted |
| [1466](./1466-a-client-is-its-own-principal-and-a-machine-client-acts-only-within-its-owning-node.md) | A client is its own principal, and a machine client acts only within its owning node | Accepted |
| [1481](./1481-the-composition-layer-serves-the-api-reference-only-where-a-host-enables-it-and-each-management-problem-says-when-it-occurs.md) | The composition layer serves the API reference only where a host enables it, and each management problem says when it occurs | Accepted |
| [1483](./1483-every-management-error-is-a-problem-document-that-its-route-declares.md) | Every management error is a problem document that its route declares | Accepted |
| [1513](./1513-management-responses-carry-strong-entity-tags-that-preconditions-compare-as-rfc-9110-says.md) | Management responses carry strong entity tags that preconditions compare as RFC 9110 says | Accepted |
| [1537](./1537-the-platform-console-reads-the-global-directorys-placements-moves-retired-names-and-feed-reads-through-the-control-plane-cell.md) | The platform console reads the global directory's placements, moves, retired names and feed reads through the control-plane cell | Accepted |

### Protocol endpoints, grants and tokens

| ADR | Title | Status |
| --- | --- | --- |
| [1026](./1026-resource-servers-own-scopes-settings-and-keys-and-decide-a-clients-scopes-and-token-audiences.md) | Resource servers own scopes, settings and keys, and decide a client's scopes and token audiences | Accepted |
| [1028](./1028-the-revocation-endpoint-revokes-refresh-tokens-and-their-families-and-always-answers-200.md) | The revocation endpoint revokes refresh tokens and their families, and always answers 200 | Accepted |
| [1039](./1039-requested-claims-acr-and-auth-time-follow-the-request-and-the-authentication-event.md) | Requested claims, acr and auth_time follow the request and the authentication event | Accepted |
| [1059](./1059-the-device-authorization-grant-is-a-pending-request-in-the-grant-store-approved-out-of-band.md) | The device authorization grant is a pending request in the grant store, approved out of band | Accepted |
| [1081](./1081-consent-is-a-durable-record-of-decided-and-granted-scopes-enforced-at-the-authorization-endpoint.md) | Consent is a durable record of decided and granted scopes, enforced at the authorization endpoint | Accepted |
| [1085](./1085-ciba-is-a-pending-request-in-the-grant-store-delivered-by-poll-ping-or-push.md) | CIBA is a pending request in the grant store, delivered by poll, ping or push | Accepted |
| [1088](./1088-front-channel-logout-and-session-management-are-available-but-disabled-by-default.md) | Front-channel logout and session management are available but disabled by default | Accepted |
| [1089](./1089-a-pushed-authorization-request-is-a-single-use-client-bound-grant-expanded-before-anything-is-trusted.md) | A pushed authorization request is a single-use, client-bound grant expanded before anything is trusted | Accepted |
| [1093](./1093-a-pairwise-subject-is-a-one-way-projection-of-the-principal-over-a-verified-sector.md) | A pairwise subject is a one-way projection of the principal over a verified sector | Accepted |
| [1097](./1097-access-tokens-are-sender-constrained-by-dpop-or-mutual-tls-through-one-proof-of-possession-seam.md) | Access tokens are sender-constrained by DPoP or mutual TLS through one proof-of-possession seam | Accepted |
| [1101](./1101-token-exchange-issues-delegation-and-impersonation-tokens-from-tokens-the-tenant-issued.md) | Token exchange issues delegation and impersonation tokens from tokens the tenant issued | Accepted |
| [1112](./1112-every-end-of-a-session-runs-one-termination-seam-once-revoking-the-grants-issued-under-it.md) | Every end of a session runs one termination seam, once, revoking the grants issued under it | Accepted |
| [1114](./1114-an-openid-response-is-written-by-a-content-negotiated-response-formatter-json-by-default.md) | An OpenID response is written by a content-negotiated response formatter, JSON by default | Accepted |
| [1141](./1141-a-response-type-is-a-whole-value-and-the-listed-values-alone-control-front-channel-tokens.md) | A response type is a whole value, and the listed values alone control front-channel tokens | Accepted |
| [1144](./1144-authorization-codes-are-bound-to-an-s256-pkce-challenge-unless-an-attested-client-uses-the-nonce.md) | Authorization codes are bound to an S256 PKCE challenge unless an attested client uses the nonce | Accepted |
| [1158](./1158-the-tenant-signs-an-access-token-and-its-client-and-targeted-resource-servers-bound-it.md) | The tenant signs an access token, and its client and targeted resource servers bound it | Accepted |
| [1167](./1167-the-server-validates-the-tokens-it-issued-under-one-policy.md) | The server validates the tokens it issued under one policy | Accepted |
| [1168](./1168-introspection-reports-a-token-active-only-to-the-party-that-consumes-it.md) | Introspection reports a token active only to the party that consumes it | Accepted |
| [1187](./1187-a-client-signed-jwt-is-short-lived-its-lifetime-capped-from-its-earliest-asserted-start.md) | A client-signed JWT is short-lived, its lifetime capped from its earliest asserted start | Accepted |
| [1192](./1192-dynamic-client-registration-rides-the-client-and-grant-stores-authorized-by-single-use-initial-access-tokens.md) | Dynamic client registration rides the client and grant stores, authorized by single-use initial access tokens | Accepted |
| [1201](./1201-authorization-responses-are-delivered-by-registered-response-mode-handlers.md) | Authorization responses are delivered by registered response-mode handlers | Accepted |
| [1203](./1203-redirect-uris-are-matched-exactly-as-written-and-their-kinds-are-narrowed-by-settings.md) | Redirect URIs are matched exactly, as written, and their kinds are narrowed by settings | Accepted |
| [1212](./1212-deleting-a-client-resource-server-principal-or-tenant-removes-what-it-owns.md) | Deleting a client, resource server, principal or tenant removes what it owns | Accepted |
| [1216](./1216-a-refresh-token-rotates-unless-it-is-bound-and-rotation-spends-it-with-its-successor-atomically.md) | A refresh token rotates unless it is bound, and rotation spends it with its successor atomically | Accepted |
| [1217](./1217-a-reused-refresh-token-revokes-its-family-unless-it-is-a-retry-within-an-opt-in-interval.md) | A reused refresh token revokes its family unless it is a retry within an opt-in interval | Accepted |
| [1218](./1218-ended-grants-are-removed-after-a-retention-period-in-bounded-batches.md) | Ended grants are removed after a retention period in bounded batches | Accepted |
| [1220](./1220-an-end-user-session-is-a-grant-keyed-by-its-sid-bounded-by-idle-and-absolute-lifetimes.md) | An end-user session is a grant keyed by its sid, bounded by idle and absolute lifetimes | Accepted |
| [1222](./1222-a-grant-is-changed-by-a-read-modify-write-and-a-revocation-that-retry-a-lost-race.md) | A grant is changed by a read-modify-write and a revocation that retry a lost race | Accepted |
| [1223](./1223-a-session-that-ends-unused-is-terminated-once-in-the-background.md) | A session that ends unused is terminated once, in the background | Accepted |
| [1225](./1225-every-grant-that-issues-tokens-for-a-subject-validates-it.md) | Every grant that issues tokens for a subject validates it | Accepted |
| [1297](./1297-a-refresh-token-family-expires-at-a-fixed-horizon-that-the-token-response-announces.md) | A refresh token family expires at a fixed horizon that the token response announces | Accepted |
| [1314](./1314-protocol-endpoints-keep-the-http-methods-their-specifications-require.md) | Protocol endpoints keep the HTTP methods their specifications require | Accepted |
| [1380](./1380-logout-ends-the-session-found-in-server-state-confirmed-when-unsure-and-notifies-relying-parties.md) | Logout ends the session found in server state, confirmed when unsure, and notifies relying parties | Accepted |
| [1395](./1395-grant-payloads-have-one-versioned-serializer-and-a-stored-record-missing-written-members-fails-closed.md) | Grant payloads have one versioned serializer, and a stored record missing written members fails closed | Accepted |
| [1401](./1401-userinfo-authenticates-an-access-token-returns-enricher-built-claims-and-audits-disclosures-on-opt-in.md) | UserInfo authenticates an access token, returns enricher-built claims, and audits disclosures on opt-in | Accepted |
| [1498](./1498-protocol-endpoints-answer-the-x-fapi-interaction-id-header.md) | Protocol endpoints answer the x-fapi-interaction-id header | Accepted |

### Client authentication and outbound calls

| ADR | Title | Status |
| --- | --- | --- |
| [1102](./1102-a-client-authenticates-with-a-single-use-jwt-assertion-signed-by-its-key-or-its-secret.md) | A client authenticates with a single-use JWT assertion signed by its key or its secret | Accepted |
| [1106](./1106-a-clients-jwks-uri-key-set-is-fetched-when-needed-shared-between-callers-and-never-served-stale.md) | A client's jwks_uri key set is fetched when needed, shared between callers, and never served stale | Accepted |
| [1145](./1145-a-client-authenticates-only-with-its-registered-method-which-a-registered-descriptor-names.md) | A client authenticates only with its registered method, which a registered descriptor names | Accepted |
| [1155](./1155-jwts-exchanged-with-a-client-follow-its-registered-metadata-within-its-effective-ceilings.md) | JWTs exchanged with a client follow its registered metadata within its effective ceilings | Accepted |
| [1161](./1161-every-owners-public-keys-have-one-source-and-are-imported-under-one-key-policy.md) | Every owner's public keys have one source and are imported under one key policy | Accepted |
| [1172](./1172-a-forwarded-client-certificate-is-decoded-by-the-decoder-registered-for-its-format.md) | A forwarded client certificate is decoded by the decoder registered for its format | Accepted |
| [1173](./1173-a-mutual-tls-client-is-authenticated-by-its-registered-certificate-chained-to-configured-trust-anchors.md) | A mutual-TLS client is authenticated by its registered certificate, chained to configured trust anchors | Accepted |
| [1176](./1176-dpop-proofs-are-created-and-validated-by-a-jose-service.md) | DPoP proofs are created and validated by a JOSE service | Accepted |
| [1259](./1259-the-built-in-revocation-sources-check-ocsp-and-every-crl-form-rfc-5280-defines.md) | The built-in revocation sources check OCSP and every CRL form RFC 5280 defines | Accepted |
| [1315](./1315-calls-to-caller-supplied-urls-share-one-guarded-bounded-client-and-one-single-flight-helper.md) | Calls to caller-supplied URLs share one guarded, bounded client and one single-flight helper | Accepted |
| [1365](./1365-no-url-the-server-publishes-or-compares-takes-its-origin-from-the-requests-host.md) | No URL the server publishes or compares takes its origin from the request's Host | Accepted |
| [1399](./1399-failed-client-authentications-are-limited-per-remote-address-by-default.md) | Failed client authentications are limited per remote address by default | Accepted |
| [1400](./1400-client-certificate-revocation-is-checked-by-configured-sources-under-the-clients-revocation-mode.md) | Client certificate revocation is checked by configured sources under the client's revocation mode | Accepted |
| [1532](./1532-outbound-mail-is-a-port-that-composes-each-queued-message-at-delivery-for-a-replaceable-transport-with-smtp-and-amazon-ses-adapters.md) | Outbound mail is a port that composes each queued message at delivery for a replaceable transport, with SMTP and Amazon SES adapters | Accepted |

### Secrets and keys

| ADR | Title | Status |
| --- | --- | --- |
| [1050](./1050-a-secret-is-generated-by-the-server-revealed-once-and-never-cached.md) | A secret is generated by the server, revealed once and never cached | Accepted |
| [1068](./1068-elliptic-curves-are-one-extensible-catalog-and-an-imported-point-is-checked-against-its-curve.md) | Elliptic curves are one extensible catalog, and an imported point is checked against its curve | Accepted |
| [1104](./1104-a-key-type-is-one-registered-descriptor-and-public-keys-are-imported-and-stored-by-encoding.md) | A key type is one registered descriptor, and public keys are imported and stored by encoding | Accepted |
| [1169](./1169-every-tenant-is-provisioned-with-a-persisted-key-for-each-configured-algorithm-it-uses.md) | Every tenant is provisioned with a persisted key for each configured algorithm it uses | Accepted |
| [1235](./1235-stored-secrets-and-grant-payloads-are-protected-by-a-key-hierarchy-under-an-external-root-key.md) | Stored secrets and grant payloads are protected by a key hierarchy under an external root key | Accepted |
| [1260](./1260-a-key-wrapper-is-one-open-contract-and-each-key-management-service-has-a-key-wrapper-package.md) | A key wrapper is one open contract, and each key management service has a key-wrapper package | Accepted |
| [1268](./1268-an-asymmetric-secrets-public-key-is-stored-beside-it-and-read-without-its-private-key.md) | An asymmetric secret's public key is stored beside it and read without its private key | Accepted |
| [1320](./1320-a-rotated-client-secret-overlaps-its-replacement-until-it-expires-or-is-deleted.md) | A rotated client secret overlaps its replacement until it expires or is deleted | Accepted |
| [1391](./1391-a-client-secret-is-a-one-way-verifier-unless-its-method-keys-from-its-utf-8-octets.md) | A client secret is a one-way verifier unless its method keys from its UTF-8 octets | Accepted |
| [1403](./1403-a-stored-secret-has-an-active-window-inside-its-validity-window-honored-on-every-use.md) | A stored secret has an active window inside its validity window, honored on every use | Accepted |
| [1404](./1404-a-tenants-provisioned-keys-roll-over-ahead-of-retirement-and-expire-after-a-grace.md) | A tenant's provisioned keys roll over ahead of retirement and expire after a grace | Accepted |
| [1407](./1407-a-master-key-rotates-its-data-keys-are-rewrapped-and-it-is-destroyed-once-unnamed.md) | A master key rotates, its data keys are rewrapped, and it is destroyed once unnamed | Accepted |
| [1408](./1408-an-offline-host-command-rewraps-every-master-key-under-the-configured-root-and-recovery-keys.md) | An offline host command rewraps every master key under the configured root and recovery keys | Accepted |
| [1414](./1414-a-tenant-can-wrap-its-master-keys-under-a-root-key-it-controls.md) | A tenant can wrap its master keys under a root key it controls | Accepted |
| [1471](./1471-a-tenants-signing-and-encryption-keys-can-be-held-in-a-key-management-service.md) | A tenant's signing and encryption keys can be held in a key management service | Accepted |
| [1472](./1472-signing-and-content-key-unwrapping-are-asynchronous-from-the-jose-algorithm-to-every-caller.md) | Signing and content-key unwrapping are asynchronous from the JOSE algorithm to every caller | Accepted |
| [1474](./1474-a-remote-key-provider-is-described-by-data-and-reads-signs-and-decrypts-by-key-identifier.md) | A remote key provider is described by data and reads, signs and decrypts by key identifier | Accepted |
| [1476](./1476-the-management-api-creates-a-tenants-remote-key-and-binds-one-only-after-proving-it.md) | The management API creates a tenant's remote key and binds one only after proving it | Accepted |
| [1478](./1478-a-background-job-destroys-the-key-management-service-keys-that-no-stored-secret-names.md) | A background job destroys the key management service keys that no stored secret names | Accepted |
| [1479](./1479-a-protocol-clients-and-a-bffs-keys-can-be-held-in-a-key-management-service.md) | A protocol client's and a BFF's keys can be held in a key management service | Accepted |
| [1539](./1539-the-key-model-is-a-package-pair-of-ncode-jose-and-secrets-management-stays-in-ncode-identity-and-builds-on-it.md) | The key model is a package pair of NCode.Jose, and secrets management stays in NCode.Identity and builds on it | Accepted |
| [1540](./1540-a-secret-keys-private-material-stays-encrypted-in-memory-under-a-per-process-aes-gcm-key-behind-the-key-models-seam.md) | A secret key's private material stays encrypted in memory under a per-process AES-GCM key behind the key model's seam | Accepted |
| [1542](./1542-each-key-management-service-has-a-remote-key-provider-package-in-ncode-jose-and-a-key-wrapper-package-in-ncode-identity.md) | Each key management service has a remote-key provider package in NCode.Jose and a key-wrapper package in NCode.Identity | Accepted |

### JOSE, JWT, COSE and the protocol client

| ADR | Title | Status |
| --- | --- | --- |
| [1118](./1118-ml-dsa-post-quantum-signatures-ship-in-the-core-libraries-over-the-bcl-mldsa-type.md) | ML-DSA post-quantum signatures ship in the core libraries over the BCL MLDsa type | Accepted |
| [1119](./1119-a-di-free-jwk-package-models-keys-sets-and-thumbprints-and-key-types-register-their-rules.md) | A DI-free JWK package models keys, sets and thumbprints, and key types register their rules | Accepted |
| [1122](./1122-jwt-claim-values-map-to-and-from-json-by-their-declared-type-alone.md) | JWT claim values map to and from JSON by their declared type alone | Accepted |
| [1123](./1123-a-numericdate-and-a-whole-number-a-remote-party-sends-are-read-strictly-through-shared-readers.md) | A NumericDate and a whole number a remote party sends are read strictly through shared readers | Accepted |
| [1126](./1126-the-ecdh-es-concat-kdf-digest-is-sha-256-and-a-test-oracle-must-conform-to-the-rfc.md) | The ECDH-ES Concat KDF digest is SHA-256, and a test oracle must conform to the RFC | Accepted |
| [1154](./1154-jwts-are-validated-only-as-signed-tokens-by-requirements-and-handlers-under-the-callers-stated-policy.md) | JWTs are validated only as signed tokens, by requirements and handlers under the caller's stated policy | Accepted |
| [1273](./1273-the-protocol-client-validates-id-tokens-and-their-token-hashes-under-openid-connect-core.md) | The protocol client validates ID tokens and their token hashes under OpenID Connect Core | Accepted |
| [1274](./1274-the-protocol-client-validates-logout-tokens-and-records-each-only-after-the-client-handles-it.md) | The protocol client validates logout tokens and records each only after the client handles it | Accepted |
| [1275](./1275-the-protocol-client-pushes-authorization-requests-whenever-the-provider-offers-par.md) | The protocol client pushes authorization requests whenever the provider offers PAR | Accepted |
| [1276](./1276-the-oauth-and-openid-connect-wire-vocabulary-lives-in-a-dependency-free-package.md) | The OAuth and OpenID Connect wire vocabulary lives in a dependency-free package | Accepted |
| [1278](./1278-token-validation-failures-carry-a-machine-readable-code-set-where-the-failure-is-detected.md) | Token validation failures carry a machine-readable code set where the failure is detected | Accepted |
| [1280](./1280-the-protocol-client-validates-and-decrypts-every-provider-issued-jwt-through-one-core-under-registered-algorithms.md) | The protocol client validates and decrypts every provider-issued JWT through one core under registered algorithms | Accepted |
| [1282](./1282-the-jose-library-implements-neither-none-nor-rsa1-5-and-a-failed-jwe-decryption-reveals-no-cause.md) | The JOSE library implements neither none nor RSA1_5, and a failed JWE decryption reveals no cause | Accepted |
| [1285](./1285-the-protocol-client-is-a-framework-free-library-over-the-familys-jose-stack-and-named-key-rings.md) | The protocol client is a framework-free library over the family's JOSE stack and named key rings | Accepted |
| [1286](./1286-the-protocol-client-binds-tokens-with-dpop-whenever-the-provider-supports-it.md) | The protocol client binds tokens with DPoP whenever the provider supports it | Accepted |
| [1300](./1300-the-protocol-client-authenticates-with-a-key-rings-tls-client-certificate-and-its-issuers-certificates.md) | The protocol client authenticates with a key ring's TLS client certificate and its issuers' certificates | Accepted |
| [1301](./1301-the-protocol-client-reads-userinfo-as-json-or-a-registered-jwt-under-the-familys-claim-mapping.md) | The protocol client reads UserInfo as JSON or a registered JWT under the family's claim mapping | Accepted |
| [1336](./1336-the-protocol-client-bounds-every-call-with-a-polly-core-pipeline-and-retries-only-safe-requests.md) | The protocol client bounds every call with a Polly.Core pipeline and retries only safe requests | Accepted |
| [1389](./1389-one-algorithm-name-serves-every-key-type-and-curve-it-declares-and-ecdh-es-agreements-are-registered.md) | One algorithm name serves every key type and curve it declares, and ECDH-ES agreements are registered | Accepted |
| [1390](./1390-the-opt-in-eddsa-package-implements-ed25519-ed448-x25519-and-x448-clean-room-over-okp-keys.md) | The opt-in EdDSA package implements Ed25519, Ed448, X25519 and X448 clean-room over OKP keys | Accepted |
| [1392](./1392-ecdsa-and-eddsa-algorithms-are-fully-specified-and-bound-to-their-curve-and-es256k-is-opt-in.md) | ECDSA and EdDSA algorithms are fully specified and bound to their curve, and ES256K is opt-in | Accepted |
| [1398](./1398-a-key-is-generated-on-one-named-curve-and-only-symmetric-keys-are-checked-by-size.md) | A key is generated on one named curve, and only symmetric keys are checked by size | Accepted |
| [1405](./1405-selective-disclosure-jwts-are-an-opt-in-package-that-issues-presents-and-verifies-over-the-jwt-validator.md) | Selective Disclosure JWTs are an opt-in package that issues, presents and verifies over the JWT validator | Accepted |
| [1409](./1409-cose-messages-are-an-opt-in-package-family-over-system-formats-cbor-and-the-familys-keys-and-algorithms.md) | COSE messages are an opt-in package family over System.Formats.Cbor and the family's keys and algorithms | Accepted |
| [1410](./1410-a-cwt-is-validated-fail-closed-and-its-claims-are-read-only-after-its-cose-layer-verifies.md) | A CWT is validated fail-closed, and its claims are read only after its COSE layer verifies | Accepted |
| [1543](./1543-the-json-value-model-and-the-whole-second-time-helpers-go-with-ncode-jose-and-the-payload-serializer-and-periods-stay.md) | The JSON value model and the whole-second time helpers go with NCode.Jose, and the payload serializer and periods stay | Accepted |

### Accounts, interactive login and audit

| ADR | Title | Status |
| --- | --- | --- |
| [1035](./1035-an-end-user-is-one-tenant-scoped-principal-that-every-authentication-entry-point-resolves-to.md) | An end user is one tenant-scoped principal that every authentication entry point resolves to | Accepted |
| [1047](./1047-observation-is-a-fault-isolated-event-seam-that-audit-specializes-and-protocol-errors-reach-once.md) | Observation is a fault-isolated event seam that audit specializes and protocol errors reach once | Accepted |
| [1051](./1051-a-local-account-belongs-to-one-local-connection-behind-a-named-pluggable-store-seam.md) | A local account belongs to one local connection behind a named pluggable store seam | Accepted |
| [1055](./1055-subject-metadata-lives-on-the-principal-and-projects-into-tokens-as-nested-claims-at-issuance.md) | Subject metadata lives on the principal and projects into tokens as nested claims at issuance | Accepted |
| [1057](./1057-local-account-management-is-an-opt-in-capability-that-provisions-the-principal-eagerly-and-authorizes-per-tenant.md) | Local-account management is an opt-in capability that provisions the principal eagerly and authorizes per tenant | Accepted |
| [1062](./1062-the-op-serves-an-opt-in-interactive-sign-in-and-consent-surface-with-a-pluggable-credential-verifier.md) | The OP serves an opt-in interactive sign-in and consent surface with a pluggable credential verifier | Accepted |
| [1182](./1182-the-frontend-bootstraps-issuer-is-the-serving-tenants-and-its-api-base-is-root-relative.md) | The frontend bootstrap's issuer is the serving tenant's and its API base is root-relative | Accepted |
| [1193](./1193-the-interactive-surface-uses-the-tenant-route-host-only-cookies-and-one-shared-single-page-bundle-helper.md) | The interactive surface uses the tenant route, host-only cookies and one shared single-page bundle helper | Accepted |
| [1229](./1229-a-blocked-disabled-or-deleted-end-user-loses-its-sessions-and-is-refused-with-access-denied.md) | A blocked, disabled or deleted end user loses its sessions and is refused with access_denied | Accepted |
| [1230](./1230-an-end-user-changes-their-password-through-an-optional-seam-and-keeps-only-the-current-session.md) | An end user changes their password through an optional seam and keeps only the current session | Accepted |
| [1236](./1236-a-password-is-judged-by-one-policy-wherever-it-is-set.md) | A password is judged by one policy wherever it is set | Accepted |
| [1237](./1237-failed-password-attempts-are-limited-per-account-and-a-refusal-costs-what-a-wrong-password-costs.md) | Failed password attempts are limited per account, and a refusal costs what a wrong password costs | Accepted |
| [1238](./1238-a-password-is-hashed-and-verified-in-its-nfc-form-on-every-path.md) | A password is hashed and verified in its NFC form on every path | Accepted |
| [1239](./1239-a-password-is-verified-in-the-same-time-whether-or-not-its-account-exists.md) | A password is verified in the same time whether or not its account exists | Accepted |
| [1253](./1253-a-tenant-brands-its-sign-in-pages-through-settings-and-the-bundle-mounts-over-the-hosts-page.md) | A tenant brands its sign-in pages through settings, and the bundle mounts over the host's page | Accepted |
| [1283](./1283-audit-records-are-cloudtrail-shaped-json-with-an-indexable-envelope.md) | Audit records are CloudTrail-shaped JSON with an indexable envelope | Accepted |
| [1303](./1303-audit-records-are-kept-in-an-indexed-store-that-each-replica-writes-in-batches.md) | Audit records are kept in an indexed store that each replica writes in batches | Accepted |
| [1402](./1402-the-interactive-surface-renders-in-the-locale-the-request-prefers-among-the-registered-ui-locales.md) | The interactive surface renders in the locale the request prefers among the registered UI locales | Accepted |
| [1533](./1533-an-end-user-verifies-an-email-address-resets-a-password-and-signs-in-with-a-second-factor-through-one-time-email-codes.md) | An end user verifies an email address, resets a password and signs in with a second factor through one-time email codes | Accepted |
| [1534](./1534-a-tenants-audit-records-stream-to-its-endpoints-read-forward-from-the-audit-store-and-signed-as-standard-webhooks.md) | A tenant's audit records stream to its endpoints, read forward from the audit store and signed as Standard Webhooks | Accepted |
| [1535](./1535-a-tenant-signs-users-in-through-named-connections-and-a-local-account-belongs-to-one.md) | A tenant signs users in through named connections, and a local account belongs to one | Accepted |
| [1536](./1536-a-platforms-global-plane-is-a-standalone-directory-and-a-dedicated-control-plane-cell-and-every-other-cell-runs-and-is-managed-on-its-own.md) | A platform's global plane is a standalone directory and a dedicated control-plane cell, and every other cell runs and is managed on its own | Accepted |

### Frontend, BFF and browser security

| ADR | Title | Status |
| --- | --- | --- |
| [1064](./1064-one-frontend-platform-of-shared-packages-and-thin-app-shells-serves-every-web-surface.md) | One frontend platform of shared packages and thin app shells serves every web surface | Accepted |
| [1084](./1084-the-playground-explores-the-recommended-flow-and-the-conformance-harness-measures-the-published-spec-surface.md) | The Playground explores the recommended flow and the conformance harness measures the published spec surface | Accepted |
| [1151](./1151-every-frontend-workspace-builds-and-tests-from-one-preset-that-fails-on-warnings-and-oversized-chunks.md) | Every frontend workspace builds and tests from one preset that fails on warnings and oversized chunks | Accepted |
| [1152](./1152-the-frontend-pins-node-and-pnpm-once-gates-dependencies-by-release-age-and-tracks-supported-upstreams.md) | The frontend pins Node and pnpm once, gates dependencies by release age, and tracks supported upstreams | Accepted |
| [1255](./1255-the-management-consoles-url-is-its-navigation-state-and-every-scopes-surface-has-its-own-address.md) | The management console's URL is its navigation state, and every scope's surface has its own address | Accepted |
| [1256](./1256-every-page-the-server-writes-has-a-strict-content-security-policy-and-is-framed-only-by-design.md) | Every page the server writes has a strict Content-Security-Policy and is framed only by design | Accepted |
| [1290](./1290-the-bff-keeps-each-session-as-an-encrypted-server-side-record-under-a-cookie-handle.md) | The BFF keeps each session as an encrypted server-side record under a cookie handle | Accepted |
| [1291](./1291-the-bff-refreshes-a-sessions-token-single-flight-under-a-lease-its-winner-releases-by-owner-token.md) | The BFF refreshes a session's token single-flight under a lease its winner releases by owner token | Accepted |
| [1292](./1292-the-bffs-cookie-authenticates-only-guarded-endpoints-which-refuse-cross-site-requests-and-reload-cookieless-navigations.md) | The BFF's cookie authenticates only guarded endpoints, which refuse cross-site requests and reload cookieless navigations | Accepted |
| [1293](./1293-the-bff-ends-sessions-by-a-guarded-logout-form-post-and-by-back-channel-logout-through-indexes.md) | The BFF ends sessions by a guarded logout form post and by back-channel logout through indexes | Accepted |
| [1294](./1294-a-bff-client-is-registered-with-explicit-metadata-not-a-bff-security-profile.md) | A BFF client is registered with explicit metadata, not a bff security profile | Accepted |
| [1381](./1381-the-bff-serves-client-and-exchanged-tokens-without-a-lease-and-forwards-remote-apis-through-yarp.md) | The BFF serves client and exchanged tokens without a lease and forwards remote APIs through YARP | Accepted |
| [1382](./1382-the-bffs-browser-security-headers-and-its-client-key-endpoint-are-each-opt-in-for-the-host.md) | The BFF's browser security headers and its client-key endpoint are each opt-in for the host | Accepted |
| [1433](./1433-a-bff-host-checks-every-endpoints-bff-metadata-at-start-and-again-whenever-the-endpoints-change.md) | A BFF host checks every endpoint's BFF metadata at start and again whenever the endpoints change | Accepted |
| [1434](./1434-open-tabs-learn-that-a-bff-session-ended-from-its-next-answer-not-a-pushed-event.md) | Open tabs learn that a BFF session ended from its next answer, not a pushed event | Accepted |
| [1435](./1435-server-rendered-and-blazor-hosts-use-the-bff-session-through-pages-hubs-and-opt-in-packages.md) | Server-rendered and Blazor hosts use the BFF session through pages, hubs and opt-in packages | Accepted |
| [1437](./1437-the-management-console-is-a-confidential-client-whose-own-bff-host-serves-only-the-console.md) | The management console is a confidential client whose own BFF host serves only the console | Accepted |
| [1438](./1438-the-management-console-holds-no-token-and-reads-its-session-from-its-bff.md) | The management console holds no token and reads its session from its BFF | Accepted |
| [1439](./1439-a-bff-loads-its-configured-key-rings-at-start-and-refuses-frontends-naming-an-unknown-ring.md) | A BFF loads its configured key rings at start and refuses frontends naming an unknown ring | Accepted |
| [1441](./1441-a-bff-connection-ends-with-its-session-even-when-idle-and-every-watcher-learns-at-once.md) | A BFF connection ends with its session even when idle, and every watcher learns at once | Accepted |
| [1442](./1442-a-bff-serves-the-frontends-its-configuration-lists-each-selected-per-request-by-an-open-rule.md) | A BFF serves the frontends its configuration lists, each selected per request by an open rule | Accepted |
| [1443](./1443-a-bff-session-ends-when-its-frontend-is-removed-or-registered-as-another-client.md) | A BFF session ends when its frontend is removed or registered as another client | Accepted |
| [1447](./1447-each-host-composes-forwarded-header-trust-and-strict-transport-security-from-one-general-package.md) | Each host composes forwarded-header trust and Strict-Transport-Security from one general package | Accepted |
| [1492](./1492-the-familys-id-logo-is-vendored-from-an-ncodegroup-brand-release-and-every-web-app-shows-its-icon.md) | The family's {id} logo is vendored from an NCodeGroup/brand release, and every web app shows its icon | Accepted |
| [1516](./1516-the-frontends-are-themed-with-ncode-brands-instrument-design-system-taken-from-a-vendored-release.md) | The frontends are themed with NCode Brand's Instrument design system, taken from a vendored release | Accepted |
