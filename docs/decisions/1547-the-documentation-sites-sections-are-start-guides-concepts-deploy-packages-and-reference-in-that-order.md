# 1547. The documentation site's sections are Start, Guides, Concepts, Deploy, Packages and Reference, in that order

- **Status:** Accepted
- **Date:** 2026-12-07
- **Deciders:** NCode Group
- **Refines:** [project-template ADR-0095](project-template/0095-a-web-frontend-uses-typescript-react-and-mui-and-a-documentation-site-uses-starlight.md)

## Context

NCode Identity's documentation site is built from `docs/site/` by the NCodeGroup/docs toolchain, as project-template
ADR-0095 says of a project's documentation site. It is laid out on the toolchain's product master page
([NCodeGroup/docs ADR-1024](https://github.com/NCodeGroup/docs/blob/v0.25.1/docs/decisions/1024-a-site-is-laid-out-on-one-of-two-master-pages.md))
and starts from what `pnpm run site new --kind product` writes
([NCodeGroup/docs ADR-1027](https://github.com/NCodeGroup/docs/blob/v0.25.1/docs/decisions/1027-a-new-site-starts-from-the-starter-that-site-new-writes.md)).
On a product, each top-level group of `sidebar` in `site.config.json` is a section: the site bar names each section
and links its first page, and the navigation shows the section being read. The toolchain fixes the first section's
shape: it is labelled `Start`, its first entry is the landing page labelled `Overview`, and its second is
`start/quick-start`
([NCodeGroup/docs ADR-1026](https://github.com/NCodeGroup/docs/blob/v0.25.1/docs/decisions/1026-a-sites-navigation-has-one-shape-and-a-site-cannot-replace-a-part-the-toolchain-ships.md)).
A section with no page stops the build
([NCodeGroup/docs `CONTRACT.md`](https://github.com/NCodeGroup/docs/blob/v0.25.1/CONTRACT.md), section 2).

The product has readers with different goals: a developer who signs users in or calls the management API, an operator
who deploys the hosts, and a developer who composes the packages into a host of their own. It ships 68 packages under
`src/`, which [`AGENTS.md`](../../AGENTS.md)'s Layout groups into capability families, the host, console and
directory images, and the host and directory charts
([ADR-1505](1505-every-release-publishes-the-host-console-and-directory-images-the-charts-and-the-openapi-document-at-its-version.md)).

## Decision

**The site has six sections, in this order: Start, Guides, Concepts, Deploy, Packages and Reference. A section's pages
are in a folder of `docs/site/` named for it in lower case, apart from the landing page, `index.mdx` at its root, and
a section joins `sidebar` in the change that writes its first page.**

1. **Start** holds the landing page (`index`, labelled `Overview`), the quick start (`start/quick-start`, the local
   stack of `hosts/NCode.Identity.OpenId.LocalDev` running to a first sign-in) and what the product is and is not
   (`start/what-it-is-and-is-not`), in that order.
2. **Guides** holds one page per situation a developer is in: signing users in and asking their consent, registering
   clients, running tenants, managing keys, putting a backend for frontend in front of a browser app, and calling the
   management API.
3. **Concepts** holds the model the guides rely on: tenants and cells, settings, secrets and the key hierarchy, and
   extensibility.
4. **Deploy** holds what an operator runs: the host images, the charts, migrations, configuration and hardening.
5. **Packages** holds one page per capability family that `AGENTS.md`'s Layout names under `src/`, each with its
   packages.
6. **Reference** holds the facts a reader looks up: `reference/configuration`, `reference/management-api`,
   `reference/metrics` and `reference/audit-records`, in that order, then the API map in `reference/api-map/`.
7. **The navigation.** Start and Reference list their pages by slug, in the order items 1 and 6 give, and Reference
   ends with a nested group labelled `API map` that lists the folder `reference/api-map/` with `autogenerate`. Every
   other section lists its folder with `autogenerate`, ordered by each page's `sidebar.order`, and has no nested group.
8. **A section joins with its pages.** A section enters `sidebar` in the change that writes its first page, at its
   place in this order whatever order the sections are written in, so the site bar never names a section that has no
   page.

## Options considered

- **Packages before Guides,** the order of a library's site. Rejected: most readers come to run the server or to call
  it, not to compose packages, and a reader picks a package once a guide has shown what it does.
- **Deploy inside Guides.** Rejected: an operator reads the images, the charts and the configuration as one path, and
  a developer's guides would bury it.
- **Concepts before Guides.** Rejected: Start's quick start comes first by the toolchain's rule, and a reader opens a
  concept when a guide sends them there.
- **Nested groups by topic inside each section.** Rejected: each section holds a handful of pages, a nested group hides
  them behind a click, and the site bar already splits the site by section.
- **Start, Guides, Concepts, Deploy, Packages and Reference, each a folder (chosen).**

## Consequences

- Each story that writes a section adds its group to `sidebar` at its place.
- A page's folder is its section, so moving a page to another section changes its URL.
- Smell: a section in `sidebar` with no page, a page outside its section's folder, or a nested group in a section other
  than Reference.

## References

- `docs/site/site.config.json` — the site's navigation
- [NCodeGroup/docs ADR-1024](https://github.com/NCodeGroup/docs/blob/v0.25.1/docs/decisions/1024-a-site-is-laid-out-on-one-of-two-master-pages.md)
  — the product master page
- [NCodeGroup/docs ADR-1026](https://github.com/NCodeGroup/docs/blob/v0.25.1/docs/decisions/1026-a-sites-navigation-has-one-shape-and-a-site-cannot-replace-a-part-the-toolchain-ships.md)
  — the navigation's one shape
- [NCodeGroup/docs ADR-1027](https://github.com/NCodeGroup/docs/blob/v0.25.1/docs/decisions/1027-a-new-site-starts-from-the-starter-that-site-new-writes.md)
  — the starter
- [project-template ADR-0095](project-template/0095-a-web-frontend-uses-typescript-react-and-mui-and-a-documentation-site-uses-starlight.md)
  — a documentation site uses Starlight
- [`AGENTS.md`](../../AGENTS.md) — the Layout's capability families
- [#1088](https://github.com/NCodeGroup/identity/issues/1088) (this decision)
