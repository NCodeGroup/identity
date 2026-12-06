#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    The NCode.Identity Definition of Done — the single entrypoint CI and developers both run.

.DESCRIPTION
    Restores, builds (net10, warnings and vulnerability advisories as errors in CI), and tests the whole family
    with coverage. Runs identically locally and in CI so "it passes on my machine" means "it passes in the pipeline".

    The gate is the same everywhere; only its presentation adapts. Every run writes its test results to
    artifacts/test-results (cleared first, so a report never mixes in an earlier run) and prints a test digest and a
    stage/duration table. A full run also writes the merged coverage report to artifacts/coverage (index.html is the
    browsable report). On GitHub Actions each stage is a collapsible log group, a failure is annotated with the stage
    that broke, and the job summary shows the stage table, the test results, and the coverage summary (ADR-1143).

    The test stage tests every test project under tests/ except the end-to-end suites (the *.EndToEnd.Tests projects),
    which ./build/e2e.ps1 runs.

    The openapi version stage runs the fixture tests of ./build/openapi-version.ps1, which stamps a release's version
    into the OpenAPI document, and a full run's openapi document stage generates the host's OpenAPI document at
    artifacts/openapi/v1.json from the build output, which CI uploads (ADR-1505).

    The build guards stage checks the guards of Directory.Build.targets (ADR-1197, ADR-1385, ADR-1501, ADR-1519)
    against fixture projects.

    The markdown stage runs node .template/check-markdown.mjs, which checks each relative link and heading anchor in the
    Markdown files Git lists, as CI's Markdown checks job does. Node.js comes from PATH, or from .template/Use-Node.ps1;
    without it, or outside a Git working tree, the stage is skipped, saying why.

    The brand kit stage runs the fixture tests of ./build/brand-kit.ps1, which end with the repository's own kits. It
    checks brand/ and frontend/packages/brand against their locks and that both name one release, so it needs Node.js on
    PATH, the release .node-version names (ADR-1492, ADR-1516); the Landing section's prelude in AGENTS.md,
    ./.template/Use-Node.ps1, puts it there.

    The brand watch stage runs the fixture tests of ./build/brand-watch.ps1, the weekly watch's script, with GitHub's
    command line stubbed, so it is build-free and offline (ADR-1516).

    The script helpers stage runs the fixture tests of ./build/script-helpers.ps1, the functions the build scripts share.

    The node image pins stage runs the fixture tests of ./build/node-image-pins.ps1, which end with the repository's own
    Dockerfiles: each FROM that names a Node image pins, by digest, the major .node-version names (ADR-1152, ADR-1248).

    The pinned node stage runs the fixture tests of ./build/Use-PinnedNode.ps1, which ./build/frontend-install.ps1
    dot-sources to put the Node.js release .node-version names on PATH: the newest NVS install of its major under the
    nvs home, else .template/Use-Node.ps1's selection.

    The image checks stage runs the fixture tests of ./build/image-contract.ps1 and of each host Dockerfile's
    Dockerfile.test.ps1 against stand-in inspections, and checks that each Dockerfile sets the settings, port and
    labels its check requires (ADR-1248).

    The chart versions stage runs the fixture tests of ./build/chart-versions.ps1, which end with the repository's own
    charts: each chart's version and appVersion are the version version.json holds (ADR-1505).

    The registry tag digest stage runs the fixture tests of ./build/registry-tag-digest.ps1 against a local listener
    that stands in for GHCR, so it is build-free and offline (ADR-1505).

    The release tag stage runs the fixture tests of ./build/release-tag.ps1, which the publishing workflows run: a run
    publishes only on a release tag whose commit main or a release line holds (ADR-1302, ADR-1505).

.PARAMETER Configuration
    The build configuration. Defaults to Release.

.PARAMETER SkipTests
    Build only; skip the test + coverage stage.

.PARAMETER Fast
    Local inner-loop accelerator (NOT a CI-parity gate; the local pre-push gate is -Fast -Affected): parallelizes
    project builds and skips the non-correctness stages (coverage collection, NuGet packing and the OpenAPI document).
    Test assemblies run in parallel in every mode, so -Fast does not change that. Compile warnings-as-errors and
    analyzers stay on, but NuGet vulnerability advisories (NU1901-1904) are warnings instead of errors. The plain
    ./build/dod.ps1 (no -Fast) is the full gate that the merge queue, main and the release lines run (ADR-1263).

.PARAMETER Filter
    A `dotnet test --filter` expression; runs only the matching tests (for example `FullyQualifiedName~NCode.Identity.Time`).

.PARAMETER Affected
    Runs only the test projects that build/affected-tests.ps1 selects for the changes since the merge base of HEAD and
    -Base: the test projects in the reverse ProjectReference closure of the changed projects, all of them when a global
    build input changed, and none when no project changed. The build stage still builds the whole solution, so compile
    errors anywhere are caught. Composes with -Fast and -Filter.

.PARAMETER Base
    The commit-ish whose merge base with HEAD -Affected measures the changes from. The doc comment fill stage measures
    from the same merge base. Defaults to origin/main.

.EXAMPLE
    ./build/dod.ps1

.EXAMPLE
    ./build/dod.ps1 -Fast

.EXAMPLE
    ./build/dod.ps1 -Fast -Filter 'FullyQualifiedName~TokenEndpoint'

.EXAMPLE
    ./build/dod.ps1 -Fast -Affected
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [switch]$SkipTests,
    [switch]$Fast,
    [string]$Filter,
    [switch]$Affected,
    [string]$Base = 'origin/main'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $repoRoot 'NCode.Identity.slnx'
$testResults = Join-Path $repoRoot 'artifacts/test-results'
$onGitHub = $env:GITHUB_ACTIONS -eq 'true'

# Enforce the strict gate: warnings-as-errors and NuGet vulnerability advisories (NU1901-1904) fail the build.
# -Fast is a genuine local build: leaving CI unset keeps compile warnings-as-errors (unconditional in the props) but
# demotes vulnerability advisories to warnings, matching the local non-CI experience. The caller's CI value is restored
# on exit so a full run cannot leak CI mode into a later -Fast run in the same shell.
$originalCi = $env:CI
$env:CI = if ($Fast) { $null } else { 'true' }

$stages = [System.Collections.Generic.List[object]]::new()
$passed = $false
$testsSkipped = $false

function Format-Duration([TimeSpan]$Elapsed) {
    if ($Elapsed.TotalSeconds -lt 60) {
        return $Elapsed.TotalSeconds.ToString('0.0', [System.Globalization.CultureInfo]::InvariantCulture) + ' s'
    }
    return '{0}m {1:00}s' -f [int][Math]::Floor($Elapsed.TotalMinutes), $Elapsed.Seconds
}

function Invoke-Step {
    param([string]$Name, [scriptblock]$Action)
    if ($onGitHub) {
        Write-Host "::group::$Name"
    }
    else {
        Write-Host "=== $Name ===" -ForegroundColor Cyan
    }
    $stage = [pscustomobject]@{ Name = $Name; Passed = $false; Elapsed = [TimeSpan]::Zero }
    $stages.Add($stage)
    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    try {
        & $Action
        if ($LASTEXITCODE -ne 0) {
            throw "$Name failed with exit code $LASTEXITCODE."
        }
        $stage.Passed = $true
    }
    finally {
        $stage.Elapsed = $stopwatch.Elapsed
        if ($onGitHub) {
            Write-Host '::endgroup::'
        }
    }
}

# The stage table: printed locally, and on GitHub placed at the TOP of the job summary — above the test and coverage
# sections the stages appended while running — so the verdict and the stage that broke are the first thing a reader
# sees.
function Write-StageSummary {
    $total = [TimeSpan]::Zero
    foreach ($stage in $stages) {
        $total += $stage.Elapsed
    }
    $verdict = if ($passed) { 'PASSED' } else { 'FAILED' }
    $mode = if ($Fast) { 'fast gate' } else { 'full gate' }
    if ($Filter) {
        $mode += ', filtered tests'
    }
    if ($Affected) {
        $mode += ', affected tests'
    }

    Write-Host "`nStages ($mode, $Configuration):"
    foreach ($stage in $stages) {
        $color = if ($stage.Passed) { 'Green' } else { 'Red' }
        Write-Host ('  {0,-28} {1,-6} {2,10}' -f $stage.Name, $(if ($stage.Passed) { 'ok' } else { 'FAILED' }), (Format-Duration $stage.Elapsed)) -ForegroundColor $color
    }
    Write-Host ('  {0,-28} {1,-6} {2,10}' -f 'total', '', (Format-Duration $total))

    if (-not $onGitHub -or -not $env:GITHUB_STEP_SUMMARY) {
        return
    }
    $icon = if ($passed) { '✅' } else { '❌' }
    $failedStage = $stages | Where-Object { -not $_.Passed } | Select-Object -First 1
    $headline = if ($failedStage) { "$icon Definition of Done: $verdict at ``$($failedStage.Name)``" } else { "$icon Definition of Done: $verdict" }
    $lines = @("## $headline", '', "_$([char]::ToUpperInvariant($mode[0]) + $mode.Substring(1)), $Configuration._", '', '| | Stage | Duration |', '| :-: | :-- | --: |')
    foreach ($stage in $stages) {
        $lines += "| $(if ($stage.Passed) { '✅' } else { '❌' }) | $($stage.Name) | $(Format-Duration $stage.Elapsed) |"
    }
    $lines += "| | **Total** | **$(Format-Duration $total)** |"
    $lines += ''
    try {
        $existing = if (Test-Path -LiteralPath $env:GITHUB_STEP_SUMMARY) { Get-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Raw } else { '' }
        Set-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value (($lines -join "`n") + "`n" + $existing) -Encoding utf8 -NoNewline
    }
    catch {
        # Presentation must never decide the verdict.
        Write-Warning "Could not write the job summary: $($_.Exception.Message)"
    }
}

Push-Location $repoRoot
try {
    Invoke-Step 'agent customizations' {
        & (Join-Path $PSScriptRoot 'tests\agent-customizations.tests.ps1')
        $global:LASTEXITCODE = 0
    }
    Invoke-Step 'affected-tests selector' {
        & (Join-Path $PSScriptRoot 'tests\affected-tests.tests.ps1')
        $global:LASTEXITCODE = 0
    }
    Invoke-Step 'test-projects lister' {
        & (Join-Path $PSScriptRoot 'tests\test-projects.tests.ps1')
        $global:LASTEXITCODE = 0
    }
    Invoke-Step 'e2e runner' {
        & (Join-Path $PSScriptRoot 'tests\e2e.tests.ps1')
        $global:LASTEXITCODE = 0
    }
    Invoke-Step 'build script help' {
        & (Join-Path $PSScriptRoot 'tests\script-help.tests.ps1')
        $global:LASTEXITCODE = 0
    }
    # The conformance runner's credential script must generate what the LocalDev AppHost generates: both are held to one
    # golden fixture, which the C# side's test reads too. Build-free, so it runs with the other script checks.
    Invoke-Step 'conformance seed credentials' {
        # A child process, so nothing the test sets (it exercises -SetEnvironment) reaches the later stages.
        & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'tests' 'conformance-seed-credentials.tests.ps1')
    }

    Invoke-Step 'tool-restore' { dotnet tool restore }
    Invoke-Step 'format (csharpier check)' { dotnet csharpier check . }

    # ADR index gate: the index in docs/decisions/README.md is maintained by hand, and hand-maintenance demonstrably fails
    # (build/adr-index.ps1 lists what it checks). Cheap and build-free, so it runs before the slow stages. Its fixture
    # tests end with the repository's own index, so a problem there fails the stage with the problem named.
    Invoke-Step 'adr index' {
        & (Join-Path $PSScriptRoot 'tests\adr-index.tests.ps1')
        $global:LASTEXITCODE = 0
    }

    # Markdown gate: CI's required Markdown checks job runs the same check (project-template ADR-0064), so a broken
    # relative link or heading anchor fails here first. Build-free, so it runs before the slow stages.
    Invoke-Step 'markdown' {
        if (-not (Test-Path -LiteralPath .git)) {
            'Skipped: this folder is not a Git working tree, so it has no Markdown files Git lists.'
            $global:LASTEXITCODE = 0
            return
        }
        if (-not (Get-Command node -ErrorAction Ignore) -and (Test-Path -LiteralPath .template/Use-Node.ps1)) {
            try { . ./.template/Use-Node.ps1 } catch { "$_"; $global:LASTEXITCODE = 1; return }
        }
        if (Get-Command node -ErrorAction Ignore) { node .template/check-markdown.mjs }
        else {
            ('Skipped: Node.js is not on PATH. CI runs node .template/check-markdown.mjs in its Markdown checks job; ' +
                'install Node.js LTS to run it here too.')
            $global:LASTEXITCODE = 0
        }
    }

    # Doc-comment citation gate: a /// comment ships in the package's XML documentation and, for HTTP contracts, in
    # the OpenAPI document, where an ADR number or a docs/decisions/ link means nothing to a consumer. Build-free, so it
    # runs before the slow stages. Its fixture tests end with the repository's own src/ and tests/.
    Invoke-Step 'doc comment citations' {
        & (Join-Path $PSScriptRoot 'tests\doc-comment-citations.tests.ps1')
        $global:LASTEXITCODE = 0
    }

    # Doc-comment fill gate: a doc paragraph a change adds or edits fills its lines within 120 columns (ADR-1515). Only
    # the paragraphs the change touches since its merge base with -Base are checked, so the stage is as cheap as the
    # change is small. Build-free, so it runs before the slow stages. Its fixture tests run first.
    Invoke-Step 'doc comment fill' {
        & (Join-Path $PSScriptRoot 'tests\doc-comment-fill.tests.ps1')
        $problems = @(& (Join-Path $PSScriptRoot 'doc-comment-fill.ps1') -Base $Base)
        $problems | ForEach-Object { Write-Host $_ }
        if ($problems.Count -gt 0) { throw "doc comment fill found $($problems.Count) problem(s)." }
        $global:LASTEXITCODE = 0
    }

    # Brand kit gate: every file under brand/ but its README is vendored from an NCodeGroup/brand release and pinned by
    # SHA-256 in brand/brand.lock.json (ADR-1492), and so is every file under frontend/packages/brand/vendor in that
    # folder's lock (ADR-1516). The stage checks both against their locks and that both name one release. Offline and
    # build-free, so it runs before the slow stages. Its fixture tests end with the repository's own kits, and it needs
    # Node.js on PATH.
    Invoke-Step 'brand kit' {
        & (Join-Path $PSScriptRoot 'tests\brand-kit.tests.ps1')
        $global:LASTEXITCODE = 0
    }

    # The weekly brand watch's script (.github/workflows/brand-watch.yml) is build-free and offline, because its tests
    # stub gh, so it runs before the slow stages (ADR-1516).
    Invoke-Step 'brand watch' {
        & (Join-Path $PSScriptRoot 'tests\brand-watch.tests.ps1')
        $global:LASTEXITCODE = 0
    }

    # Favicon copies gate: each web app carries copies of the kit's favicon files because a frontend build reads only
    # src/. Build-free, so it runs before the slow stages. Its fixture tests end with the repository's own kit and apps.
    Invoke-Step 'favicon copies' {
        & (Join-Path $PSScriptRoot 'tests\favicon-copies.tests.ps1')
        $global:LASTEXITCODE = 0
    }

    # Script helpers gate: the functions the build scripts dot-source are build-free, so they are tested before the
    # slow stages.
    Invoke-Step 'script helpers' {
        & (Join-Path $PSScriptRoot 'tests\script-helpers.tests.ps1')
        $global:LASTEXITCODE = 0
    }

    # Node image pins gate: a Dockerfile's FROM can't read .node-version, so the Node major each host Dockerfile names
    # is checked against it (ADR-1152, ADR-1248). Build-free, so it runs before the slow stages. Its fixture tests end
    # with the repository's own Dockerfiles.
    Invoke-Step 'node image pins' {
        & (Join-Path $PSScriptRoot 'tests\node-image-pins.tests.ps1')
        $global:LASTEXITCODE = 0
    }

    # Pinned node gate: build/frontend-install.ps1 puts the .node-version release on PATH through
    # build/Use-PinnedNode.ps1, whose fixture tests drive each NVS layout. Build-free.
    Invoke-Step 'pinned node' {
        & (Join-Path $PSScriptRoot 'tests\Use-PinnedNode.tests.ps1')
        $global:LASTEXITCODE = 0
    }

    # Image checks gate: each host Dockerfile's check and the contract script it runs are tested against stand-in
    # inspections, and each Dockerfile must set what its check requires (ADR-1248). Build-free, so it runs before the
    # slow stages; project-template's Container image check runs the checks against the built images.
    Invoke-Step 'image checks' {
        & (Join-Path $PSScriptRoot 'tests\image-contract.tests.ps1')
        & (Join-Path $PSScriptRoot 'tests\dockerfile-checks.tests.ps1')
        $global:LASTEXITCODE = 0
    }

    # Chart versions gate: each chart's version and appVersion are the release version version.json holds, so a release's
    # charts name its images (ADR-1505). Build-free, so it runs before the slow stages. Its fixture tests end with the
    # repository's own charts.
    Invoke-Step 'chart versions' {
        & (Join-Path $PSScriptRoot 'tests\chart-versions.tests.ps1')
        $global:LASTEXITCODE = 0
    }

    # The OpenAPI version script's fixture tests are build-free as well, so they run before the slow stages.
    Invoke-Step 'openapi version' {
        & (Join-Path $PSScriptRoot 'tests\openapi-version.tests.ps1')
        $global:LASTEXITCODE = 0
    }

    # The package version script of the Publish packages workflow is build-free too, so it runs before the slow stages.
    Invoke-Step 'package version' {
        & (Join-Path $PSScriptRoot 'tests\package-version.tests.ps1')
        $global:LASTEXITCODE = 0
    }

    # The release tag check of the publishing workflows runs against fixture git repositories, so it is build-free and
    # runs before the slow stages.
    Invoke-Step 'release tag' {
        & (Join-Path $PSScriptRoot 'tests\release-tag.tests.ps1')
        $global:LASTEXITCODE = 0
    }

    # The registry tag lookup of the Publish OpenAPI document workflow is checked against a local listener
    # that stands in for GHCR, so the stage is build-free and offline.
    Invoke-Step 'registry tag digest' {
        & (Join-Path $PSScriptRoot 'tests\registry-tag-digest.tests.ps1')
        $global:LASTEXITCODE = 0
    }

    # The build's guards in Directory.Build.targets are checked against fixture projects that import the file alone,
    # with no restore, so the stage is build-free and runs before the slow stages.
    Invoke-Step 'build guards' {
        & (Join-Path $PSScriptRoot 'tests\build-guards.tests.ps1')
        $global:LASTEXITCODE = 0
    }

    Invoke-Step 'restore' { dotnet restore $solution }
    # Build also PACKS: GeneratePackageOnBuild (Directory.Build.targets) emits each shippable .nupkg + .snupkg to
    # artifacts/packages as part of the build, so there is no separate pack step. -Fast builds projects in parallel
    # (-maxcpucount) and skips packing, which is a publishing artifact rather than a correctness gate.
    Invoke-Step 'build' {
        if ($Fast) {
            dotnet build $solution --configuration $Configuration --no-restore -maxcpucount -p:GeneratePackageOnBuild=false
        }
        else {
            dotnet build $solution --configuration $Configuration --no-restore
        }
    }

    # EF model-drift gate: fail if a host context has model changes no migration captures. The dev database
    # is Postgres, applied by the migration worker (ADR-1073), so migrations are authoritative — an un-migrated model
    # edit must fail pre-push and in CI, when the feature is added. The cell's two contexts share the dev database
    # (OpenID data + the developer DataProtection key ring) and the directory has its own, so all three are checked.
    # Reuses the build output (--no-build); exit code 1 = pending changes. The Database project carries the cell's
    # design-time factories, so it is both project and startup; the directory host carries its own.
    Invoke-Step 'ef model drift' {
        dotnet ef migrations has-pending-model-changes `
            --no-build `
            --configuration $Configuration `
            --project hosts/NCode.Identity.OpenId.Host.Database/NCode.Identity.OpenId.Host.Database.csproj `
            --startup-project hosts/NCode.Identity.OpenId.Host.Database/NCode.Identity.OpenId.Host.Database.csproj `
            --context OpenIdDbContext
        if ($LASTEXITCODE -ne 0) {
            throw "ef model drift (OpenIdDbContext) failed with exit code $LASTEXITCODE."
        }
        dotnet ef migrations has-pending-model-changes `
            --no-build `
            --configuration $Configuration `
            --project hosts/NCode.Identity.OpenId.Host.Database/NCode.Identity.OpenId.Host.Database.csproj `
            --startup-project hosts/NCode.Identity.OpenId.Host.Database/NCode.Identity.OpenId.Host.Database.csproj `
            --context DeveloperDataProtectionDbContext
        if ($LASTEXITCODE -ne 0) {
            throw "ef model drift (DeveloperDataProtectionDbContext) failed with exit code $LASTEXITCODE."
        }
        dotnet ef migrations has-pending-model-changes `
            --no-build `
            --configuration $Configuration `
            --project hosts/NCode.Identity.OpenId.GlobalDirectory.Host/NCode.Identity.OpenId.GlobalDirectory.Host.csproj `
            --startup-project hosts/NCode.Identity.OpenId.GlobalDirectory.Host/NCode.Identity.OpenId.GlobalDirectory.Host.csproj `
            --context DirectoryDbContext
    }

    # Writes artifacts/openapi/v1.json from the build output, which CI uploads as the openapi artifact (ADR-1505).
    if (-not $Fast) {
        Invoke-Step 'openapi document' {
            & (Join-Path $PSScriptRoot 'openapi.ps1') -Configuration $Configuration -NoBuild
        }
    }

    if (-not $SkipTests) {
        Invoke-Step 'test' {
            # Results go to one directory that is cleared first: the test-project TestResults folders would otherwise
            # accumulate every past run, and a wildcard over them merges stale coverage into the report.
            if (Test-Path -LiteralPath $testResults) {
                Remove-Item -LiteralPath $testResults -Recurse -Force
            }
            # The end-to-end suites (the *.EndToEnd.Tests projects) are not part of this gate; ./build/e2e.ps1 runs them.
            $projects = (& (Join-Path $PSScriptRoot 'test-projects.ps1') -Root $repoRoot).Tests
            if ($Affected) {
                $selection = & (Join-Path $PSScriptRoot 'affected-tests.ps1') -Root $repoRoot -Base $Base
                foreach ($reason in $selection.Reasons) {
                    Write-Host $reason
                }
                if (-not $selection.All) {
                    if ($selection.Projects.Count -eq 0) {
                        Write-Host 'No test project is affected; skipping the tests.'
                        $script:testsSkipped = $true
                        $global:LASTEXITCODE = 0
                        return
                    }
                    $projects = $selection.Projects
                }
            }
            # A solution filter narrows `dotnet test` to the selected projects; its solution path is relative
            # to the filter itself, which lives in artifacts/.
            $artifacts = Join-Path $repoRoot 'artifacts'
            New-Item -ItemType Directory -Force -Path $artifacts | Out-Null
            $testTarget = Join-Path $artifacts 'tests.slnf'
            $solutionFilter = @{
                solution = @{
                    path     = '../NCode.Identity.slnx'
                    projects = [string[]]@($projects | ForEach-Object { $_.Replace('/', '\') })
                }
            }
            $json = ConvertTo-Json -InputObject $solutionFilter -Depth 4
            [IO.File]::WriteAllText($testTarget, $json, [System.Text.UTF8Encoding]::new($false))
            $junitLogger = "junit;LogFilePath=$(Join-Path $testResults '{assembly}-{framework}.junit.xml')"
            $testArguments = @(
                $testTarget,
                '--configuration', $Configuration,
                '--no-build',
                '--results-directory', $testResults,
                "--logger:$junitLogger"
            )
            if (-not $Fast) {
                # Coverage is collected per test host, so it is unaffected by running the assemblies in parallel.
                # coverage.runsettings sets the coverage scope: hand-written code, without generated sources or EF
                # migrations (ADR-1143). -Fast skips coverage collection.
                $testArguments += '--collect:XPlat Code Coverage'
                $testArguments += '--settings', (Join-Path $PSScriptRoot 'coverage.runsettings')
            }
            if ($Filter) {
                $testArguments += '--filter', $Filter
            }
            # Test assemblies run in parallel across cores in every mode (RunConfiguration.MaxCpuCount=0); xUnit already
            # parallelizes collections within each assembly.
            $testArguments += '--', 'RunConfiguration.MaxCpuCount=0'
            dotnet test @testArguments

            # Report whatever ran — failures are exactly when the digest and annotations matter — then let the test
            # run's own exit code decide the stage.
            $testExitCode = $LASTEXITCODE
            & (Join-Path $PSScriptRoot 'test-report.ps1') -Path 'artifacts/test-results/*.junit.xml' -Title '.NET tests' -Root $repoRoot
            $global:LASTEXITCODE = $testExitCode
        }

        # -Fast skips coverage collection, and a skipped test stage collects none, so there is nothing to merge.
        if (-not $Fast -and -not $testsSkipped) {
            Invoke-Step 'coverage report' {
                # Merge this run's per-project cobertura files into one report (Cobertura + HTML + summaries). The echoed
                # "Line coverage: NN%" line lets a CI system scrape the overall percentage, and the merged,
                # repository-relative Cobertura.xml is what Codecov ingests for per-line diff coverage.
                & (Join-Path $PSScriptRoot 'coverage-report.ps1') `
                    -Path 'artifacts/test-results/*/coverage.cobertura.xml' `
                    -TargetDirectory 'artifacts/coverage' `
                    -Title '.NET coverage' `
                    -ArtifactName 'coverage' `
                    -Root $repoRoot
            }
        }
    }

    $passed = $true
    Write-StageSummary
    # Keep this the final line: it is the documented pass signal (AGENTS.md, the push protocol).
    Write-Host "`nDefinition of Done: PASSED" -ForegroundColor Green
}
catch {
    # Name the broken stage in the run's Annotations panel, so the cause is visible without opening the log.
    if ($onGitHub) {
        $message = $_.Exception.Message.Replace('%', '%25').Replace("`r", '%0D').Replace("`n", '%0A')
        Write-Host "::error title=Definition of Done::$message"
    }
    if (-not $passed) {
        Write-StageSummary
    }
    throw
}
finally {
    $env:CI = $originalCi
    Pop-Location
}
