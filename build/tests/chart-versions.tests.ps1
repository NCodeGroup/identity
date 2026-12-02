#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks build/chart-versions.ps1 against fixture charts and against the repository's own charts.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$checker = Join-Path $PSScriptRoot '..' 'chart-versions.ps1'
$fixtureRoot = Join-Path ([System.IO.Path]::GetTempPath()) "identity-chart-versions-$([guid]::NewGuid().ToString('N'))"
$testCount = 0

# Builds a charts folder and a version.json under a named fixture and returns both paths. The hashtable maps a chart
# folder to its Chart.yaml's text.
function New-Fixture([string]$Name, [string]$VersionJson, [hashtable]$ChartFiles) {
    $charts = Join-Path $fixtureRoot $Name 'charts'
    $versionFile = Join-Path $fixtureRoot $Name 'version.json'
    $null = [System.IO.Directory]::CreateDirectory($charts)
    Set-Content -LiteralPath $versionFile -Value $VersionJson
    foreach ($folder in $ChartFiles.Keys) {
        $path = Join-Path $charts $folder 'Chart.yaml'
        $null = [System.IO.Directory]::CreateDirectory((Split-Path -Parent $path))
        Set-Content -LiteralPath $path -Value $ChartFiles[$folder]
    }
    return @{ Charts = $charts; Version = $versionFile }
}

function Assert-Problems([string]$Name, [hashtable]$Fixture, [string]$ReleaseVersion, [string[]]$ExpectedFragments) {
    $problems = @(& $checker -Charts $Fixture.Charts -VersionFile $Fixture.Version -Version $ReleaseVersion)
    if ($problems.Count -ne $ExpectedFragments.Count) {
        throw "Test '$Name' expected $($ExpectedFragments.Count) problem(s), got $($problems.Count): $($problems -join ' | ')"
    }
    for ($i = 0; $i -lt $ExpectedFragments.Count; $i++) {
        if (-not $problems[$i].Contains($ExpectedFragments[$i], [StringComparison]::Ordinal)) {
            throw "Test '$Name' expected problem $i to contain '$($ExpectedFragments[$i])', got '$($problems[$i])'."
        }
    }
    $script:testCount++
    Write-Host "PASS: $Name"
}

$good = "apiVersion: v2`nname: x`nversion: 0.1.0`nappVersion: `"0.1.0`"`n"

try {
    $f = New-Fixture 'matching' '{ "version": "0.1.0" }' @{ 'a' = $good; 'b' = $good }
    Assert-Problems 'charts at the version have no problems' $f '' @()

    $f = New-Fixture 'old-version' '{ "version": "0.1.0" }' @{
        'a' = "version: 0.0.9`nappVersion: `"0.1.0`"`n"
    }
    Assert-Problems 'a chart version that differs is reported' $f '' @(
        "Chart.yaml: version is '0.0.9', not 0.1.0"
    )

    $f = New-Fixture 'old-app-version' '{ "version": "0.1.0" }' @{
        'a' = "version: 0.1.0`nappVersion: '0.2.0'`n"
    }
    Assert-Problems 'an appVersion that differs is reported' $f '' @(
        "appVersion is '0.2.0'"
    )

    $f = New-Fixture 'no-app-version' '{ "version": "0.1.0" }' @{
        'a' = "version: 0.1.0`n"
    }
    Assert-Problems 'a chart without an appVersion line is reported' $f '' @(
        'has no appVersion line'
    )

    $f = New-Fixture 'explicit-version' '{ "version": "0.1.0" }' @{ 'a' = $good; 'b' = $good }
    Assert-Problems 'an explicit version is the one charts must name' $f '0.2.0' @(
        'not 0.2.0', 'not 0.2.0', 'not 0.2.0', 'not 0.2.0'
    )

    $f = New-Fixture 'no-version' '{}' @{ 'a' = $good }
    Assert-Problems 'a version.json without a version is reported' $f '' @(
        'holds no version'
    )

    $f = New-Fixture 'ordered' '{ "version": "0.1.0" }' @{
        'b' = "version: 0.0.2`nappVersion: 0.1.0`n"
        'a' = "version: 0.0.1`nappVersion: 0.1.0`n"
    }
    Assert-Problems 'problems are reported by folder in ordinal order' $f '' @(
        'charts/a/Chart.yaml: version is',
        'charts/b/Chart.yaml: version is'
    )

    $f = New-Fixture 'empty' '{ "version": "0.1.0" }' @{}
    Assert-Problems 'a charts folder with no chart is reported' $f '' @(
        'charts: holds no chart folder with a Chart.yaml'
    )

    $f = New-Fixture 'not-json' '{ "version": ' @{ 'a' = $good }
    Assert-Problems 'a version.json that is not JSON is reported with the reason' $f '' @(
        "version.json: can't be read: "
    )

    $f = New-Fixture 'capital-key' '{ "version": "0.1.0" }' @{ 'a' = "Version: 0.1.0`nappVersion: 0.1.0`n" }
    Assert-Problems 'a key in other case is not the version line' $f '' @('has no version line')

    $f = New-Fixture 'commented' '{ "version": "0.1.0" }' @{ 'a' = "version: 0.1.0 # the release`nappVersion: `"0.1.0`" # the images`n" }
    Assert-Problems 'a trailing comment is not part of the value' $f '' @()

    $f = New-Fixture 'commented-old' '{ "version": "0.1.0" }' @{ 'a' = "version: 0.0.9 # older`nappVersion: 0.1.0`n" }
    Assert-Problems 'a commented value that differs is reported without its comment' $f '' @("version is '0.0.9', not 0.1.0")

    $f = New-Fixture 'hash-in-quotes' '{ "version": "0.1.0" }' @{ 'a' = "version: 0.1.0`nappVersion: `"0.1.0#x`"`n" }
    Assert-Problems 'a hash inside quotes is part of the value' $f '' @("appVersion is '0.1.0#x'")

    $f = New-Fixture 'crlf' '{ "version": "0.1.0" }' @{ 'a' = "apiVersion: v2`r`nversion: 0.1.0`r`nappVersion: `"0.1.0`"`r`n" }
    Assert-Problems 'a Chart.yaml with CRLF line endings is read' $f '' @()

    $repository = @{
        Charts  = Join-Path $PSScriptRoot '..' '..' 'charts'
        Version = Join-Path $PSScriptRoot '..' '..' 'version.json'
    }
    Assert-Problems 'the repository charts have no problems' $repository '' @()

    Write-Host "$testCount chart-versions checks passed."
}
finally {
    if (Test-Path -LiteralPath $fixtureRoot) {
        Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
    }
}
