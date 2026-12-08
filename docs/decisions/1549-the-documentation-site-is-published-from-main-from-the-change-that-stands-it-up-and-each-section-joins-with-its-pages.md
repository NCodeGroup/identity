# 1549. The documentation site is published from main from the change that stands it up, and each section joins with its pages

- **Status:** Accepted
- **Date:** 2026-12-07
- **Deciders:** NCode Group

## Context

The caller workflow `.github/workflows/docs.yml`, which `pnpm run site new` writes, builds the site on every pull
request, runs the toolchain's layout check on it and keeps the result as an artifact, and deploys it on a push to the
default branch: its `deploy` input is true only there
([NCodeGroup/docs `README.md`](https://github.com/NCodeGroup/docs/blob/v0.25.1/README.md), "The caller workflow").
A section with no page stops the build, so `sidebar` names only the sections that have pages
([ADR-1547](1547-the-documentation-sites-sections-are-start-guides-concepts-deploy-packages-and-reference-in-that-order.md)).
The product is pre-release, and its documents describe it as it is
([ADR-1025](1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
The quick start is the page a new reader needs first.

## Decision

**The site deploys from `main` from the change that stands it up, which publishes the Start section, and each later
section is published by the change that writes its pages.**

1. **Deploying is on from the start.** `.github/workflows/docs.yml` keeps the `deploy` input `site new` writes, true
   on the default branch, from its first commit; no change turns deploying off or on.
2. **The first version holds Start.** The change that stands the site up publishes the Start section alone: the
   landing page, the quick start and what the product is and is not (ADR-1547 decision 1). The starter's placeholder
   guide, its API map page and its empty API map file are not part of it.
3. **A section is published with its pages.** A section joins `sidebar` in the change that writes its pages, at its
   place in ADR-1547's order, and is published when that change merges, once it builds and passes the layout check on
   its pull request.
4. **The address is ready first.** The Pages settings and the DNS record
   ([ADR-1548](1548-the-documentation-site-is-served-at-identity-ncode-io.md)) are in place before the change that
   stands the site up merges, so its first deployment serves the address.

## Options considered

- **Build on every pull request with `deploy` off until the sections are written.** Rejected: every pull request
  already builds and checks the pages, so holding the deployment back checks nothing more, keeps the quick start from
  readers, and takes a second change to the workflow to turn deploying on.
- **Publish once every section is written, from a branch.** Rejected: a long-lived branch drifts from the code it
  documents, and a page describes the product as it is on `main`.
- **Publish from `main` from the first change, section by section (chosen).**

## Consequences

- The address serves the Start section alone until the next section lands, and the site bar names only the sections
  that are there.
- A page that fails the build or the layout check fails its pull request, never the published site.
- Smell: a `deploy` input other than the one `site new` writes, a placeholder page on the published site, or a section
  in `sidebar` before its pages.

## References

- [NCodeGroup/docs `README.md`](https://github.com/NCodeGroup/docs/blob/v0.25.1/README.md) — "The caller workflow"
- [ADR-1547](1547-the-documentation-sites-sections-are-start-guides-concepts-deploy-packages-and-reference-in-that-order.md)
  — the sections
- [ADR-1548](1548-the-documentation-site-is-served-at-identity-ncode-io.md) — the address
- [#1088](https://github.com/NCodeGroup/identity/issues/1088) (this decision)
