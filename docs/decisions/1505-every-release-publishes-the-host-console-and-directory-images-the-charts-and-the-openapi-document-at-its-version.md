# 1505. Every release publishes the host, console and directory images, the charts and the OpenAPI document at its version

- **Status:** Accepted
- **Date:** 2026-12-02
- **Deciders:** NCode Group
- **Refines:** [project-template ADR-0071](project-template/0071-a-release-publishes-its-container-image-to-the-github-container-registry.md),
  [project-template ADR-0073](project-template/0073-each-image-is-built-for-every-platform-checked-signed-and-attested-before-release-workflows-start.md),
  [project-template ADR-0076](project-template/0076-a-release-publishes-each-helm-chart-after-its-images.md)

## Context

The host image, the console image, the directory image and the two charts are what a deployment runs
([ADR-1133](1133-the-hosted-platform-runs-only-the-published-artifacts-it-offers-self-hosters.md)). Every plan that
ships is a release tagged on `main`
([ADR-1302](1302-the-main-branch-is-the-trunk-each-shipped-plan-is-a-release-tagged-on-it-release-lines-service-stable-versions-and-packages-use-trusted-publishing.md)),
and project-template publishes a release's container images from that release alone: it builds, checks, scans, pushes,
attests and signs them, records them in the release's `image.json`, and then starts the workflows the project names
(project-template ADR-0071 and ADR-0073), and publishes the charts the `helm_chart` answer names once the release
records every image (project-template ADR-0076). Each chart pins its image tags to its own `appVersion`, so a consumer
follows the chart's version alone, and a chart must never name an image that isn't published. Client generators and
operators read the management API description without a deployment serving it, so the OpenAPI document is an artifact
of its own at the same version as the images and the charts.

## Decision

**Each release publishes the host image, the console image, the directory image, the host chart, the directory chart and
the host's OpenAPI document at the release's version, signed and attested.**

1. **The version is the release's.** A plan with a `Release:` line sets `version.json`'s version and the `version` and
   `appVersion` of both charts to it; the Definition of Done's `chart versions` stage (`build/chart-versions.ps1`) fails
   while a chart and `version.json` differ, and `.template/Publish-Release.ps1` tags `v<version>` only on a commit whose
   `version.json` holds it. The image builds read `version.json` with the git engine off
   ([ADR-1248](1248-the-host-console-and-directory-images-are-chiseled-non-root-multi-arch-digest-pinned-and-log-one-line-json.md)),
   so each image's assemblies, the charts and the document report the version the tag names. The version tag is an
   image's only tag: no `latest` moves.
2. **project-template publishes the images.** The `container_dockerfile`, `container_image` and `container_platforms`
   answers in `.copier-answers.yml` make `.github/workflows/publish-image.yml` build
   `ghcr.io/ncodegroup/ncode-identity-host`, `ghcr.io/ncodegroup/ncode-identity-management-console` and
   `ghcr.io/ncodegroup/ncode-identity-directory` for `linux/amd64` and `linux/arm64`, each on a runner of its own
   architecture; run each Dockerfile's check, `Dockerfile.test.ps1`, and the Grype scan on each; push one index per
   image under the version tag; attest its provenance and an SPDX SBOM; sign the index and each platform's image with
   cosign keyless under `https://github.com/NCodeGroup/identity/.github/workflows/publish-image.yml@refs/tags/<tag>`;
   and record every image in the release's `image.json`.
3. **The charts and the document publish once every image is recorded.** The `helm_chart` answer names both charts, so
   `publish-image.yml` starts project-template's `.github/workflows/publish-chart.yml` on the tag once it records every
   image. It publishes only a tag whose commit `main` or a protected release line holds, packages each chart at the
   release's version as its `version` and `appVersion`, pushes `oci://ghcr.io/ncodegroup/charts/ncode-identity-host` and
   `oci://ghcr.io/ncodegroup/charts/ncode-identity-directory`, never over a version GHCR holds, attests their
   provenance, signs each digest with cosign keyless under
   `https://github.com/NCodeGroup/identity/.github/workflows/publish-chart.yml@refs/tags/<tag>`, and records them in the
   release's `chart.json` (project-template ADR-0076). The `container_release_workflows` answer names
   `.github/workflows/publish-openapi.yml`, which `publish-image.yml` starts the same way, with the tag as its `tag`
   input. It publishes only a release whose tag names a commit `main` or a `release/v*` line holds
   (`build/release-tag.ps1`), and pushes `oci://ghcr.io/ncodegroup/openapi/ncode-identity-host` at the version, never
   over a version GHCR holds (`build/registry-tag-digest.ps1`). It signs the digest with cosign keyless under
   `https://github.com/NCodeGroup/identity/.github/workflows/publish-openapi.yml@refs/tags/<tag>` and attests its
   provenance.
4. **Every artifact is checked after it is pushed.** `publish-openapi.yml`'s verification job holds read permissions
   only (`contents` and `attestations`) and logs in to no registry, so a private or unreachable document package fails
   the run; it checks the document's signature, its provenance and its `info.version`. `publish-image.yml` verifies each
   image's platforms, signatures and attestations, and warns while an image's package is private
   (project-template ADR-0071); `publish-chart.yml` verifies each chart's attestation and signature with its registry
   login (project-template ADR-0076). Neither fails a release whose package is private
   ([NCodeGroup/project-template#751](https://github.com/NCodeGroup/project-template/issues/751)).
5. **A read-only job checks the release and builds the document, and the publishing job runs no build.** The `build`
   job of `publish-openapi.yml` holds `contents: read` alone: it refuses a run off the tag and every release decision 3
   doesn't publish, generates the document with `build/openapi.ps1`, stamps the release's version as its `info.version`
   with `build/openapi-version.ps1`, and uploads it. The `publish` job, which holds `packages`, `id-token` and
   `attestations` write, checks out the commit the `build` job checked, checks the document's `info.version`, and
   pushes, signs and attests it, so no package restore or third-party build code holds a publishing credential, as
   [ADR-1143](1143-ci-presents-test-results-and-hand-written-code-coverage-through-job-summaries-annotations-and-codecov.md)
   splits the privileged upload from build code. `publish-chart.yml` splits its jobs the same way
   (project-template ADR-0076).
6. **No approval gate guards the publish.** The merge is the decision to release
   ([project-template ADR-0063](project-template/0063-the-default-branch-is-always-deployable-and-the-merge-gate-is-the-only-gate.md)),
   and there is no environment approval.
7. **The OpenAPI document is generated at build time, whatever a deployment serves.** `build/openapi.ps1` builds the
   host and runs the `GenerateOpenApiDocuments` target of `Microsoft.Extensions.ApiDescription.Server` to write
   `artifacts/openapi/v1.json`, in the `Staging` environment with `LocalDevelopment:Enabled`
   ([ADR-1370](1370-a-host-runs-the-deployment-posture-unless-configured-for-local-development-and-always-names-its-root-key-provider.md)),
   an ephemeral root key, a static issuer and a control-plane cell, so the host starts without a database or a secret
   store and maps every route. `build/openapi-version.ps1` stamps a release's version as the document's
   `info.version`. The full Definition of Done generates the document, and CI uploads it as the `openapi` workflow
   artifact. Each release publishes it whatever the `ApiReference` switches of
   [ADR-1481](1481-the-composition-layer-serves-the-api-reference-only-where-a-host-enables-it-and-each-management-problem-says-when-it-occurs.md)
   say, because the document describes the product, not a deployment.

## Options considered

- **A prerelease version published from each merge to `main`.** Rejected: project-template publishes images from a
  release alone (project-template ADR-0071), and only a release has release notes, a signed tag, and the `image.json`
  record that a story blocked by an image release waits on
  ([project-template ADR-0072](project-template/0072-a-story-blocked-by-an-image-release-starts-once-the-registry-lists-its-digest.md)).
- **A build argument that sets the image's version.** Rejected: the tagged commit's `version.json` holds the release's
  version, so the build takes no argument, and project-template's build passes none.
- **A `latest` tag on each image.** Rejected: a deployment follows a chart, whose `appVersion` pins the images.
- **Publishing the charts from this repository's own workflow.** Rejected: project-template's `publish-chart.yml`
  publishes every chart the `helm_chart` answer names after the images, signs and attests each and records them in
  `chart.json`, the record a story blocked by a chart release reads.
- **Fetching the document from a running host.** Rejected: a running host needs a database and a deployment, and the
  document describes the product, not a deployment.
- **A GitHub release asset for the document.** Rejected: the OCI artifact shares the images' registry, signing,
  provenance and version.
- **Building the document in the publishing job.** Rejected: the build restores third-party packages and runs their
  build code, which would then hold the job's `packages`, `id-token` and `attestations` write permissions.
- **Every release publishes its images and charts through project-template and its document through a workflow
  project-template starts (chosen).**

## Consequences

- A consumer follows one version range, such as `>=0.1.0`, and receives the host, the console, the directory, the charts
  and the OpenAPI document together, and a chart never names an image the registry lacks.
- The pre-deploy migration Job refuses a database whose migration history is ahead of the image's migrations
  ([ADR-1180](1180-each-host-contexts-migrations-run-before-the-rollout-and-only-expand-the-schema.md)).
- A release takes as long as its slowest image build: `publish-image.yml` builds every layer from the tagged commit,
  while the `Container image` check reuses layers from the GitHub Actions cache that pushes to `main` write
  ([project-template ADR-0074](project-template/0074-images-publish-from-protected-release-lines-and-only-where-releases-publish-and-their-check-caches-layers.md)).
- A run of `publish-chart.yml` or `publish-openapi.yml` started again pushes nothing GHCR holds and adds a second
  provenance attestation to each digest, which verifies the same.
- A run of `publish-chart.yml` started before `publish-image.yml` records every image on the release, or a run of
  either on a tag whose commit neither `main` nor a release line holds, publishes nothing.
- A package created outside these workflows, including `openapi/ncode-identity-host`, needs this repository's write
  access under the package's "Manage Actions access" and public visibility. Both are GitHub settings that no workflow
  can change.

## References

- [ADR-1133](1133-the-hosted-platform-runs-only-the-published-artifacts-it-offers-self-hosters.md),
  [ADR-1143](1143-ci-presents-test-results-and-hand-written-code-coverage-through-job-summaries-annotations-and-codecov.md),
  [ADR-1180](1180-each-host-contexts-migrations-run-before-the-rollout-and-only-expand-the-schema.md),
  [ADR-1248](1248-the-host-console-and-directory-images-are-chiseled-non-root-multi-arch-digest-pinned-and-log-one-line-json.md),
  [ADR-1302](1302-the-main-branch-is-the-trunk-each-shipped-plan-is-a-release-tagged-on-it-release-lines-service-stable-versions-and-packages-use-trusted-publishing.md),
  [ADR-1458](1458-the-host-chart-deploys-the-server-and-an-opt-in-management-console-and-refuses-unsafe-releases.md),
  [ADR-1481](1481-the-composition-layer-serves-the-api-reference-only-where-a-host-enables-it-and-each-management-problem-says-when-it-occurs.md),
  [project-template ADR-0063](project-template/0063-the-default-branch-is-always-deployable-and-the-merge-gate-is-the-only-gate.md),
  [project-template ADR-0071](project-template/0071-a-release-publishes-its-container-image-to-the-github-container-registry.md),
  [project-template ADR-0072](project-template/0072-a-story-blocked-by-an-image-release-starts-once-the-registry-lists-its-digest.md),
  [project-template ADR-0073](project-template/0073-each-image-is-built-for-every-platform-checked-signed-and-attested-before-release-workflows-start.md),
  [project-template ADR-0074](project-template/0074-images-publish-from-protected-release-lines-and-only-where-releases-publish-and-their-check-caches-layers.md),
  [project-template ADR-0076](project-template/0076-a-release-publishes-each-helm-chart-after-its-images.md)
- `.github/workflows/publish-image.yml`, `.github/workflows/publish-chart.yml`, `.github/workflows/publish-openapi.yml`,
  `build/chart-versions.ps1`, `build/registry-tag-digest.ps1`, `build/release-tag.ps1`, `build/openapi.ps1`,
  `build/openapi-version.ps1`
