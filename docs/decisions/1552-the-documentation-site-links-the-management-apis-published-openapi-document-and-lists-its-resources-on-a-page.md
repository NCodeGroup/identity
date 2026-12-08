# 1552. The documentation site links the management API's published OpenAPI document and lists its resources on a page

- **Status:** Accepted
- **Date:** 2026-12-07
- **Deciders:** NCode Group

## Context

Each release publishes the host's OpenAPI document, generated at build time, to
`oci://ghcr.io/ncodegroup/openapi/ncode-identity-host` under the release's version, signed and attested
([ADR-1505](1505-every-release-publishes-the-host-console-and-directory-images-the-charts-and-the-openapi-document-at-its-version.md)),
and `oras pull ghcr.io/ncodegroup/openapi/ncode-identity-host:<version>` fetches it as `v1.json` without signing in. A
host serves the document at `/openapi/v1.json` and a Scalar page at `/scalar/v1` only where its `ApiReference` section
turns them on, as the reference host's Development configuration does
([ADR-1481](1481-the-composition-layer-serves-the-api-reference-only-where-a-host-enables-it-and-each-management-problem-says-when-it-occurs.md)).
The management operations carry the fifteen tags `ManagementOpenApiTags.Names` lists, in
`src/NCode.Identity.Server/OpenApi/ManagementOpenApiTags.cs`. A site's page imports only the toolchain's components, the
site's own and Astro's image components, never an npm package, and a site can't serve a file at a fixed URL
([NCodeGroup/docs `CONTRACT.md`](https://github.com/NCodeGroup/docs/blob/v0.25.1/CONTRACT.md), sections 6 and 7). The
toolchain builds on Starlight core alone
([NCodeGroup/docs ADR-1000](https://github.com/NCodeGroup/docs/blob/v0.25.1/docs/decisions/1000-library-sites-are-built-with-astro-starlight-core-only.md)).

## Decision

**The Reference section's `reference/management-api` page links the OpenAPI document each release publishes and lists
the management API's resources, one per tag; the site draws no OpenAPI document.**

1. **The document.** The page names `ghcr.io/ncodegroup/openapi/ncode-identity-host`, links its package page on GitHub,
   and gives the `oras pull` command that fetches a release's document.
2. **A host's own reference.** The page says that a host whose `ApiReference` section sets `DocumentEnabled` and
   `PageEnabled` serves the document and its Scalar page, as the reference host does in Development.
3. **The resources.** The page lists one entry per tag of `ManagementOpenApiTags.Names`, in the order the array in
   `ManagementOpenApiTags.cs` lists them: the tag, what it manages, and the guide that uses it.
4. **One text.** The site holds no copy of an operation, a schema or an example; the document is their one text.

## Options considered

- **Draw the document in the site.** Rejected: the toolchain ships no component that draws one and a page can't import
  one, the site can't serve the document at a fixed URL, and a host already serves a Scalar page.
- **A page per operation, written by hand.** Rejected: a second text of the document, which drifts.
- **Link a deployment's Scalar page.** Rejected: no deployment is the product's, and a host turns the page off by
  default.
- **Link the published document and list its resources (chosen).**

## Consequences

- A reader reads the operations in a tool of their own or in a host's Scalar page.
- A tag added to `ManagementOpenApiTags.Names` adds its entry to the page in the same change; no check finds a missing
  entry.
- Smell: an operation's parameters or schema written on a site page.

## References

- [ADR-1505](1505-every-release-publishes-the-host-console-and-directory-images-the-charts-and-the-openapi-document-at-its-version.md)
  — the published document
- [ADR-1481](1481-the-composition-layer-serves-the-api-reference-only-where-a-host-enables-it-and-each-management-problem-says-when-it-occurs.md)
  — a host's API reference
- [ADR-1547](1547-the-documentation-sites-sections-are-start-guides-concepts-deploy-packages-and-reference-in-that-order.md)
  — the Reference section
- [NCodeGroup/docs ADR-1000](https://github.com/NCodeGroup/docs/blob/v0.25.1/docs/decisions/1000-library-sites-are-built-with-astro-starlight-core-only.md)
  — Starlight core alone
- [#1088](https://github.com/NCodeGroup/identity/issues/1088) (this decision)
