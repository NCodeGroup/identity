# 1548. The documentation site is served at identity.ncode.io

- **Status:** Accepted
- **Date:** 2026-12-07
- **Deciders:** NCode Group

## Context

Every NCodeGroup site is served at a subdomain of `ncode.io`, `https://<name>.ncode.io/`, such as `jose.ncode.io` for
NCode.Jose
([NCodeGroup/Jose ADR-1551](https://github.com/NCodeGroup/Jose/blob/v0.7.2/docs/decisions/1551-the-documentation-site-is-narrative-guides-published-to-github-pages-and-served-at-jose-ncode-io.md)).
The organization has verified `ncode.io` for GitHub Pages, which covers every subdomain, so a new site needs only a
CNAME record `<name>` → `ncodegroup.github.io`, DNS only, in the `ncode.io` zone, and the repository's Pages settings
([NCodeGroup/docs `README.md`](https://github.com/NCodeGroup/docs/blob/v0.25.1/README.md), "One-time setup").
`pnpm run site new` takes `https://<folder name in lower case>.ncode.io` as the site's address
([NCodeGroup/docs ADR-1027](https://github.com/NCodeGroup/docs/blob/v0.25.1/docs/decisions/1027-a-new-site-starts-from-the-starter-that-site-new-writes.md)
decision 3), `https://identity.ncode.io` for this repository. A repository has one GitHub Pages site.

The hosted platform has a platform domain, `ncodeid.net`, which carries only issuers, and a brand domain, `ncodeid.com`,
which carries the hosted platform's site and docs
([ADR-1495](1495-the-hosted-platform-runs-customer-environments-as-tenants-on-production-under-the-ncodeid-net-platform-domain.md)).

## Decision

**The documentation site is served at `https://identity.ncode.io`.**

1. **The address.** `site.url` in `docs/site/site.config.json` is `https://identity.ncode.io`, with no trailing slash.
   The repository's About > Website and `PackageProjectUrl` in [`Directory.Build.props`](../../Directory.Build.props),
   which nuget.org shows as each package's project website, are `https://identity.ncode.io/` from the change that stands
   the site up.
2. **The setup.** The `ncode.io` zone has a CNAME record `identity` → `ncodegroup.github.io`, DNS only. The repository's
   Pages source is GitHub Actions, its `github-pages` environment deploys from `main` alone, and its custom domain is
   `identity.ncode.io` with HTTPS enforced. The repository holds no `CNAME` file.
3. **One address for the product's documentation.** The hosted platform's site and docs on `ncodeid.com` link this site
   for the product and hold only what the hosted service adds, and no host of `ncodeid.net` serves it.

## Options considered

- **An address under the product's own domains, such as `docs.ncodeid.com`.** Rejected: it needs the domain verified for
  the organization's Pages and a record in its zone, ties the open-source product's documentation to the hosted
  offering's brand, and sets this site apart from every other NCodeGroup site.
- **`https://ncodegroup.github.io/identity/`.** Rejected: NCodeGroup's documentation lives under `ncode.io`, and the
  base path changes once a custom domain is set.
- **A path under `ncode.io`.** Rejected: each repository's Pages site is served at a host of its own.
- **`https://identity.ncode.io` (chosen).**

## Consequences

- A person sets up the Pages settings and the DNS record once, as NCodeGroup/docs `README.md`'s "One-time setup" lists.
- Smell: a second address for the product's documentation, or a `CNAME` file in the repository.

## References

- [NCodeGroup/docs `README.md`](https://github.com/NCodeGroup/docs/blob/v0.25.1/README.md) — "One-time setup"
- [NCodeGroup/Jose ADR-1551](https://github.com/NCodeGroup/Jose/blob/v0.7.2/docs/decisions/1551-the-documentation-site-is-narrative-guides-published-to-github-pages-and-served-at-jose-ncode-io.md)
  — `jose.ncode.io`
- [ADR-1495](1495-the-hosted-platform-runs-customer-environments-as-tenants-on-production-under-the-ncodeid-net-platform-domain.md)
  — the hosted platform's domains
- [#1088](https://github.com/NCodeGroup/identity/issues/1088) (this decision)
