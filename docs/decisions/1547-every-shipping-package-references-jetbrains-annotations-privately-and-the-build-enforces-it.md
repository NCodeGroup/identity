# 1547. Every shipping package references JetBrains.Annotations privately, and the build enforces it

- **Status:** Accepted
- **Date:** 2026-12-05
- **Deciders:** NCode Group

## Context

The family's projects mark their code with the attributes of `JetBrains.Annotations`, such as `[UsedImplicitly]` and
`[PublicAPI]`, which the IDE's code analysis reads. Each attribute of the package is conditional on the
`JETBRAINS_ANNOTATIONS` symbol, which no project defines, so the compiler drops every use and no assembly of the family
references the package. A `PackageReference` flows to the consumers of the project that declares it unless it sets
`PrivateAssets="All"`, and NuGet's pack lists each reference that flows as a dependency in the package's `.nuspec`, so
every consumer of such a package restores `JetBrains.Annotations` although no code it runs uses it.

## Decision

**Every shipping package references `JetBrains.Annotations` with `PrivateAssets="All"`, so no package's `.nuspec` lists
it, and the build fails a shipping project whose reference is not private.**

1. A project whose code uses the attributes declares its own reference,
   `<PackageReference Include="JetBrains.Annotations" PrivateAssets="All" />`, and `Directory.Packages.props` holds its
   version.
2. The `RequirePrivateJetBrainsAnnotations` target of `Directory.Build.targets` fails the build of a project that packs,
   which is each project under `src/`, when its `JetBrains.Annotations` reference does not set `PrivateAssets` to `all`,
   and names the project. `build/tests/build-guards.tests.ps1` proves that the target refuses such a project and passes
   a private reference and a project that does not pack.
3. A project that does not pack, under `tests/`, `hosts/`, `analyzers/` or `benchmarks/`, references the package either
   way: nothing consumes it as a package.

## Options considered

- **Make the reference private in `Directory.Build.targets` with a `PackageReference Update`.** Rejected: a project file
  that reads as public then builds private, so it no longer says what its package depends on, and the project files that
  mark the reference private say it a second time.
- **Add the reference to every project from `Directory.Build.props`, as `Nerdbank.GitVersioning` is.** Rejected: a
  project's own `PackageReference` says which project uses a package, and only a reference every project needs sits in
  the shared build files.
- **Leave each project to mark it, with no guard.** Rejected: a project that leaves it public builds and packs with no
  sign, and only a read of its `.nuspec` shows the dependency.
- **Each project marks its reference private, and the build fails a shipping project whose reference is not (chosen).**

## Consequences

- No package of the family lists `JetBrains.Annotations` among its dependencies, so a consumer restores only the
  packages a package's code uses.
- A project under `src/` whose reference leaves out `PrivateAssets="All"` fails its build, with a message that names the
  project and this record.

## References

- `Directory.Build.targets` (`RequirePrivateJetBrainsAnnotations`), `Directory.Packages.props`,
  `build/tests/build-guards.tests.ps1`
- [ADR-1501](./1501-a-projects-top-level-folder-and-name-say-whether-it-ships-and-what-it-is.md) — which projects ship
- Issue [#1056](https://github.com/NCodeGroup/identity/issues/1056)
