# 1551. A page a reader of the product wants moves into the documentation site, and the project's own documents stay in docs

- **Status:** Accepted
- **Date:** 2026-12-07
- **Deciders:** NCode Group

## Context

[`docs/`](../README.md) holds pages a reader of the product wants beside documents only the project needs. The
reader's pages are `capabilities/`, `metrics.md`, `audit-records.md` and `first-deployed-instance.md`: package READMEs
link the capability pages, and the setup wizard's last page links `first-deployed-instance.md` on GitHub
(`frontend/apps/setup/src/DonePage.tsx`). `architecture.md` describes the product's components, but every project
ships it at `docs/architecture.md`, beside `assurance-case.md` and `best-practices-badge.md`
([project-template ADR-0023](project-template/0023-a-project-ships-the-documents-the-best-practices-silver-level-asks-for.md)),
and `best-practices-badge.md` names it as the evidence for `documentation_architecture`. The site's build checks a
page's links, samples and layout, and its search finds the page; a Markdown file on GitHub has none of these. A fact
kept in two texts drifts.

## Decision

**A page a reader of the product wants moves into the site, written there as a page of its section, and the change that
moves it deletes the file in `docs/` and points every link at the page's address. A document the project needs stays in
`docs/`, and the site links it where a reader needs it.**

1. **The pages that move,** each into its section
   ([ADR-1547](1547-the-documentation-sites-sections-are-start-guides-concepts-deploy-packages-and-reference-in-that-order.md)):
   the pages of `capabilities/` into Concepts, with its README's overview, `metrics.md` and `audit-records.md` into
   Reference, and `first-deployed-instance.md` into Deploy. `capabilities/_template.md` is deleted with them.
2. **How a page moves.** The change that writes its section rewrites the page for the site, deletes the file in
   `docs/`, and points every repository file that linked it at the page's address,
   `https://identity.ncode.io/<section>/<page>/`. The entry in `docs/README.md` stays and links the address.
3. **The documents that stay:** `architecture.md`, `assurance-case.md` and `best-practices-badge.md`, which
   project-template ADR-0023 places in `docs/`; `best-practices-criteria.md`, which the template owns; the decision
   records; the runbooks `platform-bootstrap.md`, `incident-response.md` and `tenant-move.md`; `legal/`; `replies.md`;
   `hosting-analysis.md`; `api-compatibility.md`; `backend-for-frontend.md`; `conformance-testing.md`; `conformance/`;
   and `designs/`. A site page that needs one links it on GitHub, as the Concepts section links `architecture.md`.

## Options considered

- **Keep every page in `docs/` and link it from the site.** Rejected: the reader leaves the site for GitHub, the site's
  search doesn't find the page, and the site's checks don't run on it.
- **A copy in the site beside the file in `docs/`.** Rejected: two texts of one fact drift.
- **Move `architecture.md` too.** Rejected: project-template ADR-0023 places it in `docs/`, and a template update would
  write it again.
- **A stub left at each old path.** Rejected: a stub is a second place a reader lands, and every link can name the page
  itself.
- **Move the reader's pages and keep the project's documents (chosen).**

## Consequences

- A link from a repository file to a moved page is an external link, which the Markdown check doesn't follow; the
  site's build checks the page's own links.
- The setup wizard's link and its test change with the Deploy section's change.
- Smell: a reader's page left in `docs/`, a project's document on the site, or one fact in both.

## References

- [project-template ADR-0023](project-template/0023-a-project-ships-the-documents-the-best-practices-silver-level-asks-for.md)
  — the documents every project ships
- [ADR-1547](1547-the-documentation-sites-sections-are-start-guides-concepts-deploy-packages-and-reference-in-that-order.md)
  — the sections
- [`docs/README.md`](../README.md) — the repository's documents
- [#1088](https://github.com/NCodeGroup/identity/issues/1088) (this decision)
