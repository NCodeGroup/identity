# 1248. The host, console and directory images are chiseled, non-root, multi-arch, digest-pinned and log one-line JSON

- **Status:** Accepted
- **Date:** 2026-10-24
- **Deciders:** NCode Group
- **Refines:** [project-template ADR-0008](project-template/0008-external-inputs-are-pinned-and-kept-current.md), [project-template ADR-0115](project-template/0115-a-host-logs-to-standard-output.md), [project-template ADR-0073](project-template/0073-each-image-is-built-for-every-platform-checked-signed-and-attested-before-release-workflows-start.md)

## Context

The reference host, the management console's host and the global directory's host are deployables, and each ships as a
container image that runs in Kubernetes. An image that serves a production workload has to be small, hold nothing an
attacker could use after a compromise, run without privilege, build for the architectures clusters use, and carry the
web bundle it serves, if it serves one, so the deployment needs no second artifact.

Three more forces shape the images:

- A build must be reproducible. A base image referenced by tag alone moves under the build, and a digest alone gets no
  operating-system fixes unless something moves it on purpose.
- A log aggregator parses what the container writes to standard output. A stack trace that spans lines becomes many
  entries unless the image writes one object per line.
- The version of the Node toolchain has one source, `.node-version` at the repository root, and the Dockerfile must
  agree with it.

## Decision

The host image, the console image and the directory image are chiseled, non-root, multi-arch and digest-pinned, and
they write one-line JSON logs.

### The runtime image

- The final stage of `hosts/NCode.Identity.OpenId.Host/Dockerfile` is
  `mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra`: distroless, with no shell or package manager, and with
  ICU and time-zone data. It runs as the non-root `app` user by numeric id (`USER $APP_UID`) and serves HTTPS only, on
  port 8443, so TLS ends at the pod
  ([ADR-1504](1504-the-hosts-serve-https-only-and-verify-their-certificate-at-startup.md) holds the transport rule and
  the certificate mount). The image's entry point is `dotnet`, with no init process: a runtime that starts it gives the
  container an init, such as `docker run --init` or Docker Compose's `init: true`, or a shared process namespace, as the
  host chart does
  ([ADR-1458](1458-the-host-chart-deploys-the-server-and-an-opt-in-management-console-and-refuses-unsafe-releases.md)),
  because a .NET process that is PID 1 hangs after an unhandled exception
  ([dotnet/runtime#112580](https://github.com/dotnet/runtime/issues/112580)).
- The host image builds `apps/auth` in a Node stage with the workspace's pinned pnpm, serves it from `/app/auth` with
  `InteractiveAuthentication__BundleRootPath=/app/auth`, and carries the migration worker in `/app/migrations`.
- `hosts/NCode.Identity.ManagementConsole.Host/Dockerfile` mirrors it with the same pinned bases. It builds
  `@ncodegroup/identity-app-mgmt`, serves `/app/mgmt` with `ManagementConsole__BundleRootPath=/app/mgmt`, and runs as
  UID 1654 on 8443.
- `hosts/NCode.Identity.OpenId.GlobalDirectory.Host/Dockerfile` mirrors it with the same pinned .NET bases and no Node
  stage, because the directory serves no web bundle. It runs as UID 1654 on 8443, and its own `migrate` command applies
  the directory's migrations, so the image carries no separate migration worker.
- An image carries only the `appsettings.json` of its host, never the local-development overlays
  ([ADR-1370](1370-a-host-runs-the-deployment-posture-unless-configured-for-local-development-and-always-names-its-root-key-provider.md)).

### Multi-arch without emulation

The Node and SDK stages run `FROM --platform=$BUILDPLATFORM` and publish framework-dependent for `$TARGETARCH` with no
app host, so `linux/amd64` and `linux/arm64` each build on either architecture without emulation. project-template's
`Container image` check and `publish-image.yml` build each on a runner of its own architecture
([project-template ADR-0073](project-template/0073-each-image-is-built-for-every-platform-checked-signed-and-attested-before-release-workflows-start.md)).

### The build context

`.dockerignore` is an allow-list. It excludes everything, then re-admits the root build files, `src/`, `hosts/`,
`analyzers/` and `frontend/`, minus outputs, `node_modules`, `launchSettings.json`, local settings, the Dockerfiles and
their `Dockerfile.test.ps1` checks. A new root-imported build file must be re-admitted there, or only the
`Container image` check finds it.

### The version

The build stage disables the git engine (`NBGV_GitEngine=Disabled`, no `.git` in the context), so the version comes from
`version.json` alone, whose assembly version omits git height. A release's tagged commit holds the release's version
there, so an image built from it reports that version
([ADR-1505](1505-every-release-publishes-the-host-console-and-directory-images-the-charts-and-the-openapi-document-at-its-version.md)).

### Labels

The final stage of each Dockerfile labels the image with its title (`org.opencontainers.image.title`:
`ncode-identity-host`, `ncode-identity-management-console` or `ncode-identity-directory`) and its license
(`org.opencontainers.image.licenses`: `Apache-2.0`), so every build of the image carries them. The workflow that
publishes the image adds its source, version and revision.

### Pinned base images

- Each `FROM` names the tag plus the digest of the multi-architecture index: `node:26-trixie-slim`,
  `mcr.microsoft.com/dotnet/sdk:10.0-noble`, `mcr.microsoft.com/dotnet/aspnet:10.0-noble` for the `base` stage, and
  `aspnet:10.0-noble-chiseled-extra` for the final stage. The `base` stage stays on the full image because Visual
  Studio's fast-mode debugging needs a shell; the final image never builds from it.
- No `ARG` builds a `FROM`: Dependabot cannot update one, and the digest overrides the version it names. No Dockerfile
  takes a build argument. The `# syntax=docker/dockerfile:1` frontend stays unpinned.
- The Node major is a literal. The Definition of Done's `node image pins` stage (`build/node-image-pins.ps1`) fails
  unless every `FROM` of a host Dockerfile that names a Node image names `node:<major>-trixie-slim@sha256:<digest>` for
  the major in `.node-version`. The .NET major moves with the target framework.
- Dependabot's weekly `docker` entry covers the three Dockerfile directories with at most 5 pull requests, a 3-day
  cooldown, the groups `docker-base-images` and `docker-security`, and `version-update:semver-major` ignored. It runs
  while [#36](https://github.com/NCodeGroup/identity/issues/36) pauses the other ecosystems, because a digest gets
  operating-system fixes only through it.

### Logs

- The final stage of every image sets `Logging__Console__FormatterName=json`,
  `Logging__Console__FormatterOptions__UseUtcTimestamp=true` and `Logging__Console__FormatterOptions__TimestampFormat=O`.
  Each entry is one JSON object on one line, holding the timestamp (UTC, `+00:00`), level, category, event id, message,
  state and an escaped exception.
- The migration worker logs the same way from `/app/migrations`. The `base` stage, the AppHost and
  `dotnet run` keep `simple`. An operator overrides the image with `Logging__Console__FormatterName=simple` through the
  chart's `extraEnv`, and the chart sets no logging value.

### The checks

Each Dockerfile has a check beside it, `Dockerfile.test.ps1`, which runs `build/image-contract.ps1` against a built
image given `-Image` and `-Platform`. `build/image-contract.psd1` holds what every host image keeps, the three logging
settings, the TLS contract of
[ADR-1504](1504-the-hosts-serve-https-only-and-verify-their-certificate-at-startup.md), port 8443 and the license
label, and each check names only its image's bundle paths and title label. The check fails unless
`docker image inspect` shows the platform asked for, a numeric non-root user, every setting and label both name, and
only the contract's port exposed. project-template's `Container image` check, a required check, builds each image for
`linux/amd64` and `linux/arm64` on every pull request and in the merge queue, runs the image's check and scans it with
Grype, failing on a vulnerability of high severity or above that has a fix
([project-template ADR-0064](project-template/0064-the-merge-gate-keeps-defects-off-the-default-branch-and-is-held-to-that-all-the-time.md),
[project-template ADR-0073](project-template/0073-each-image-is-built-for-every-platform-checked-signed-and-attested-before-release-workflows-start.md));
`publish-image.yml` does the same before it pushes a release's images. The Definition of Done's `image checks` stage
runs `build/image-contract.ps1`'s fixture tests and each check against stand-in inspections, and fails unless each
Dockerfile sets what its check requires. `ProgramTests` pins the `json` formatter.

## Options considered

- **A `NODE_VERSION` argument beside a digest.** Rejected: the digest overrides the version the argument names, and
  Dependabot cannot update a `FROM` built from an argument.
- **Setting the log format in the chart.** Rejected: the image run another way would write a different format. The
  setting belongs to the image, and the chart only lets an operator override it.
- **Chiseled, non-root, multi-arch and digest-pinned, with the format set in the image (chosen).** The image is small,
  holds no shell, builds reproducibly for both architectures, and writes the same logs wherever it runs.

## Consequences

- The image has no shell, so there is no `docker exec` debugging and no `HEALTHCHECK` that runs `curl`. Kubernetes
  probes `/health/live` and `/health/ready` over HTTPS.
- Under its default `Production` environment the image refuses to start until the deployment supplies production
  settings.
- The base layers of a build are reproducible. A base image moves in a pull request that Dependabot opens and the
  `Container image` check builds, so the change is reviewed.
- A Node major bump edits `.node-version` and the Dockerfile together. The Definition of Done fails when they differ,
  and Dependabot ignores a major.
- The `FROM` lines are longer than 120 columns, because a digest cannot wrap.
- The output of `docker logs` is JSON, which is harder to read by eye. An operator who reads it directly sets
  `Logging__Console__FormatterName=simple`.
- The three logging settings are a contract of the image. A change that drops one fails the image's check, and
  `ProgramTests` pins that the formatter they select writes an entry with a multi-line exception as one line that parses
  as JSON.

## References

- [ADR-1133](1133-the-hosted-platform-runs-only-the-published-artifacts-it-offers-self-hosters.md): the shipped artifact
  is the one that is run.
- [ADR-1152](1152-the-frontend-pins-node-and-pnpm-once-gates-dependencies-by-release-age-and-tracks-supported-upstreams.md): the Node major has one
  source.
- [ADR-1247](1247-the-platform-master-key-protects-the-data-protection-ring-and-an-unreadable-key-stops-the-host.md): the
  protected key ring that production settings require.
- [project-template ADR-0008](project-template/0008-external-inputs-are-pinned-and-kept-current.md): external inputs are
  pinned and kept current.
- [project-template ADR-0115](project-template/0115-a-host-logs-to-standard-output.md): logs go to standard output, and
  their format is configuration.
- [project-template ADR-0064](project-template/0064-the-merge-gate-keeps-defects-off-the-default-branch-and-is-held-to-that-all-the-time.md):
  the merge gate keeps defects off the default branch.
- [project-template ADR-0073](project-template/0073-each-image-is-built-for-every-platform-checked-signed-and-attested-before-release-workflows-start.md):
  each image is built for every platform and checked before release workflows start.
- Code: `hosts/NCode.Identity.OpenId.Host/Dockerfile`, `hosts/NCode.Identity.ManagementConsole.Host/Dockerfile`,
  `hosts/NCode.Identity.OpenId.GlobalDirectory.Host/Dockerfile`, `hosts/NCode.Identity.OpenId.Host/Dockerfile.test.ps1`,
  `hosts/NCode.Identity.ManagementConsole.Host/Dockerfile.test.ps1`,
  `hosts/NCode.Identity.OpenId.GlobalDirectory.Host/Dockerfile.test.ps1`, `build/image-contract.ps1`,
  `build/image-contract.psd1`, `build/node-image-pins.ps1`, `.dockerignore`, `.github/dependabot.yml`,
  `.github/workflows/container-image.yml`, `.github/workflows/publish-image.yml`,
  `tests/NCode.Identity.OpenId.Integration.Tests/ProgramTests.cs`.
