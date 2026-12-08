# 1550. The documentation site's samples are regions of a site test project that compiles them against the packages' public API

- **Status:** Accepted
- **Date:** 2026-12-07
- **Deciders:** NCode Group

## Context

A page includes a compiled sample by its key: a region of a file that the site's `samples` globs match, between
`// begin-snippet: Key` and `// end-snippet`, which the build fills into an empty fenced block, and a sample the build
can't place stops it
([NCodeGroup/docs ADR-1002](https://github.com/NCodeGroup/docs/blob/v0.25.1/docs/decisions/1002-a-page-includes-a-compiled-sample-by-its-key-when-the-site-is-built.md)).
The globs default to `tests/**/*.cs`, as each NCode library site uses them. In this repository 42 files under `src/`
grant `InternalsVisibleTo`, most to the package's own test project, so a sample there can call a member a reader can't,
and no test file holds a sample region yet. NCode.Jose keeps its site's samples in a test project of their own
([NCodeGroup/Jose ADR-1570](https://github.com/NCodeGroup/Jose/blob/v0.7.2/docs/decisions/1570-every-csharp-sample-in-the-readmes-and-on-the-site-is-a-compiled-test-and-the-api-map-is-generated-from-the-packages.md)).
Test projects live under `tests/`
([ADR-1501](1501-a-projects-top-level-folder-and-name-say-whether-it-ships-and-what-it-is.md)), and the Definition of
Done collects the coverage of hand-written code from them
([ADR-1143](1143-ci-presents-test-results-and-hand-written-code-coverage-through-job-summaries-annotations-and-codecov.md)).

## Decision

**Every C# sample a page shows is a region of a passing xUnit test in `tests/NCode.Identity.Site.Tests`, which no
package grants `InternalsVisibleTo`, and `samples` in `site.config.json` names that project alone.**

1. **One project.** `samples` is `["tests/NCode.Identity.Site.Tests/**/*.cs"]`, so a region in another test project is
   never a sample. The first change whose page includes a sample adds the project to the solution.
2. **The public API alone.** The project references the packages its samples use, as a consumer's project would, and
   compiles each sample against their public API.
3. **One file per page.** A page's samples are in one file named for the page, in a folder named for its section:
   `docs/site/guides/sign-in-users.mdx` has `Guides/SignInUsersSamples.cs`, in the namespace
   `NCode.Identity.Site.Guides`. Each sample is a region of a fact named `<Key>Sample_Runs`, and a sample of
   declarations sits beside the fact that uses it. A key is PascalCase and starts with its page's name, such as
   `SignInUsersRegisterClient`.
4. **No coverage.** The Definition of Done leaves the project out when it collects coverage, so a sample never stands in
   for a package's unit test.
5. **Files no test compiles.** A page shows a file of the repository that no test compiles, such as a chart's
   `values.yaml`, an `appsettings.json` or a Dockerfile, with a `file=` block
   ([NCodeGroup/docs `CONTRACT.md`](https://github.com/NCodeGroup/docs/blob/v0.25.1/CONTRACT.md), section 4), never with
   a copy.

## Options considered

- **Regions in the existing test projects, with `"samples": ["tests/**/*.cs"]`,** as each NCode library site marks them.
  Rejected: those projects see their package's internal members, so a sample could compile there and not in a reader's
  project, and every test file would share the samples' key space.
- **Samples typed into the pages.** Rejected: nothing compiles them.
- **A sample project that compiles and runs nothing.** Rejected: a sample that compiles can still show a call that
  fails.
- **A site test project compiled against the public API (chosen).**

## Consequences

- A sample that uses an internal member fails the project's build, and a sample that throws fails its fact.
- A page that names a key the project doesn't define fails the `Documentation site` workflow, which the gate doesn't
  run.
- Smell: a `samples` glob outside the project, or a page with a hand-written C# block that must compile.

## References

- [NCodeGroup/docs ADR-1002](https://github.com/NCodeGroup/docs/blob/v0.25.1/docs/decisions/1002-a-page-includes-a-compiled-sample-by-its-key-when-the-site-is-built.md)
  — samples by key
- [NCodeGroup/Jose ADR-1570](https://github.com/NCodeGroup/Jose/blob/v0.7.2/docs/decisions/1570-every-csharp-sample-in-the-readmes-and-on-the-site-is-a-compiled-test-and-the-api-map-is-generated-from-the-packages.md)
  — NCode.Jose's site samples
- [ADR-1501](1501-a-projects-top-level-folder-and-name-say-whether-it-ships-and-what-it-is.md) — the project folders
- [ADR-1143](1143-ci-presents-test-results-and-hand-written-code-coverage-through-job-summaries-annotations-and-codecov.md)
  — coverage
- [#1088](https://github.com/NCodeGroup/identity/issues/1088) (this decision)
