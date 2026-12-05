#!/usr/bin/env pwsh
#requires -version 7
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$selector = Join-Path $PSScriptRoot '..' 'affected-tests.ps1'
$fixtureRoot = Join-Path ([System.IO.Path]::GetTempPath()) "identity-affected-tests-$([guid]::NewGuid().ToString('N'))"
$testCount = 0

function Write-FixtureFile([string]$Path, [string]$Text) {
    $null = [System.IO.Directory]::CreateDirectory((Split-Path -Parent $Path))
    [System.IO.File]::WriteAllText($Path, $Text, [System.Text.UTF8Encoding]::new($false))
}

function Write-Project([string]$Root, [string]$Path, [string[]]$References) {
    $items = ($References | ForEach-Object { "<ProjectReference Include=`"$_`" />" }) -join ''
    Write-FixtureFile (Join-Path $Root $Path) "<Project Sdk=`"Microsoft.NET.Sdk`"><ItemGroup>$items</ItemGroup></Project>`n"
}

function Write-FrontendSuite([string]$Root, [string]$Path, [string]$Packages) {
    Write-FixtureFile (Join-Path $Root $Path) "<Project Sdk=`"Microsoft.NET.Sdk`"><PropertyGroup><EndToEndFrontendPackages>$Packages</EndToEndFrontendPackages></PropertyGroup></Project>`n"
}

function New-Fixture([string]$Name) {
    $root = Join-Path $fixtureRoot $Name
    Write-Project $root 'src/A/A.csproj' @()
    Write-Project $root 'src/B/B.csproj' @('..\A\A.csproj')
    Write-Project $root 'tests/A.Tests/A.Tests.csproj' @('..\..\src\A\A.csproj')
    Write-Project $root 'tests/B.Tests/B.Tests.csproj' @('..\..\src\B\B.csproj')
    Write-Project $root 'tests/B.EndToEnd.Tests/B.EndToEnd.Tests.csproj' @('..\..\src\B\B.csproj')
    return $root
}

function Assert-Selection([string]$Name, [object]$Result, [bool]$All, [string]$Projects, [string]$EndToEnd) {
    $actual = $Result.Projects -join ','
    $actualEndToEnd = $Result.EndToEndProjects -join ','
    if ($Result.All -ne $All -or $actual -ne $Projects -or $actualEndToEnd -ne $EndToEnd) {
        throw "Test '$Name' expected All=$All Projects='$Projects' EndToEnd='$EndToEnd', got All=$($Result.All) Projects='$actual' EndToEnd='$actualEndToEnd'."
    }
    $script:testCount++
    Write-Host "PASS: $Name"
}

function Invoke-Git([string]$Root, [string[]]$Arguments) {
    & git -C $Root @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "git $($Arguments -join ' ') failed in '$Root'."
    }
}

try {
    $fixture = New-Fixture 'paths'
    $bothTests = 'tests/A.Tests/A.Tests.csproj,tests/B.Tests/B.Tests.csproj'
    $endToEnd = 'tests/B.EndToEnd.Tests/B.EndToEnd.Tests.csproj'

    $result = & $selector -Root $fixture -ChangedPath 'src/A/X.cs'
    Assert-Selection 'referenced project selects every dependent test' $result $false $bothTests $endToEnd
    $result = & $selector -Root $fixture -ChangedPath 'src/B/X.cs'
    Assert-Selection 'leaf project selects its own test' $result $false 'tests/B.Tests/B.Tests.csproj' $endToEnd
    $result = & $selector -Root $fixture -ChangedPath 'tests/A.Tests/T.cs'
    Assert-Selection 'test project selects itself' $result $false 'tests/A.Tests/A.Tests.csproj' ''
    $result = & $selector -Root $fixture -ChangedPath 'tests/B.EndToEnd.Tests/T.cs'
    Assert-Selection 'end-to-end project selects itself in its own tier' $result $false '' $endToEnd
    $result = & $selector -Root $fixture -ChangedPath 'docs/x.md'
    Assert-Selection 'path under no project selects nothing' $result $false '' ''
    $result = & $selector -Root $fixture -ChangedPath 'src/Directory.Build.props'
    Assert-Selection 'nested Directory file selects all' $result $true '' ''
    $result = & $selector -Root $fixture -ChangedPath 'build/x.ps1'
    Assert-Selection 'build script selects all' $result $true '' ''
    $result = & $selector -Root $fixture -ChangedPath 'BannedSymbols.Encoding.txt'
    Assert-Selection 'banned-symbols file selects all' $result $true '' ''

    $frontendPath = 'frontend/apps/app/src/main.tsx'
    $result = & $selector -Root $fixture -ChangedPath $frontendPath
    Assert-Selection 'a frontend path selects nothing when no suite serves built bundles' $result $false '' ''
    $frontendFixture = New-Fixture 'frontend'
    Write-FrontendSuite $frontendFixture 'tests/F.EndToEnd.Tests/F.EndToEnd.Tests.csproj' '@x/app'
    $result = & $selector -Root $frontendFixture -ChangedPath $frontendPath
    Assert-Selection 'a frontend path selects the suites that serve built bundles' $result $false '' 'tests/F.EndToEnd.Tests/F.EndToEnd.Tests.csproj'
    $result = & $selector -Root $frontendFixture -ChangedPath '.node-version'
    Assert-Selection 'the Node pin selects the suites that serve built bundles' $result $false '' 'tests/F.EndToEnd.Tests/F.EndToEnd.Tests.csproj'

    $hostFixture = New-Fixture 'hosts'
    Write-Project $hostFixture 'hosts/H/H.csproj' @('..\..\src\B\B.csproj')
    Write-Project $hostFixture 'tests/H.Tests/H.Tests.csproj' @('..\..\hosts\H\H.csproj')
    Write-Project $hostFixture 'analyzers/Z/Z.csproj' @()
    Write-Project $hostFixture 'tests/Z.Tests/Z.Tests.csproj' @('..\..\analyzers\Z\Z.csproj')
    $result = & $selector -Root $hostFixture -ChangedPath 'hosts/H/X.cs'
    Assert-Selection 'a host project selects the tests that reference it' $result $false 'tests/H.Tests/H.Tests.csproj' ''
    $result = & $selector -Root $hostFixture -ChangedPath 'src/B/X.cs'
    Assert-Selection 'a package selects the tests of the hosts that reference it' $result $false 'tests/B.Tests/B.Tests.csproj,tests/H.Tests/H.Tests.csproj' $endToEnd
    $result = & $selector -Root $hostFixture -ChangedPath 'analyzers/Z/X.cs'
    Assert-Selection 'an analyzer project selects the tests that reference it' $result $false 'tests/Z.Tests/Z.Tests.csproj' ''

    $gitFixture = New-Fixture 'git'
    Invoke-Git $gitFixture @('init', '-q')
    Invoke-Git $gitFixture @('config', 'user.name', 'Affected Tests')
    Invoke-Git $gitFixture @('config', 'user.email', 'affected-tests@example.invalid')
    Invoke-Git $gitFixture @('config', 'core.autocrlf', 'false')
    Invoke-Git $gitFixture @('config', 'commit.gpgsign', 'false')
    Invoke-Git $gitFixture @('add', '-A')
    Invoke-Git $gitFixture @('commit', '-q', '-m', 'fixture')
    Write-FixtureFile (Join-Path $gitFixture 'src/B/New.cs') "class New { }`n"
    $result = & $selector -Root $gitFixture -Base HEAD
    Assert-Selection 'untracked file in git selects its tests' $result $false 'tests/B.Tests/B.Tests.csproj' $endToEnd

    Write-Host "$testCount affected-tests checks passed."
}
finally {
    if (Test-Path -LiteralPath $fixtureRoot) {
        Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
    }
}
