#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks build/node-image-pins.ps1 against fixture hosts and against the repository's own hosts.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$checker = Join-Path $PSScriptRoot '..' 'node-image-pins.ps1'
$fixtureRoot = Join-Path ([System.IO.Path]::GetTempPath()) "identity-node-image-pins-$([guid]::NewGuid().ToString('N'))"
$testCount = 0
$digest = 'a' * 64

# Builds a hosts folder and a .node-version file under a named fixture and returns both paths. The hashtable maps a host
# folder to its Dockerfile's text.
function New-Fixture([string]$Name, [string]$NodeVersion, [hashtable]$Dockerfiles) {
    $hosts = Join-Path $fixtureRoot $Name 'hosts'
    $versionFile = Join-Path $fixtureRoot $Name 'frontend' '.node-version'
    $null = [System.IO.Directory]::CreateDirectory($hosts)
    $null = [System.IO.Directory]::CreateDirectory((Split-Path -Parent $versionFile))
    Set-Content -LiteralPath $versionFile -Value $NodeVersion
    foreach ($folder in $Dockerfiles.Keys) {
        $path = Join-Path $hosts $folder 'Dockerfile'
        $null = [System.IO.Directory]::CreateDirectory((Split-Path -Parent $path))
        Set-Content -LiteralPath $path -Value $Dockerfiles[$folder]
    }
    return @{ Hosts = $hosts; Version = $versionFile }
}

function Assert-Problems([string]$Name, [string]$Hosts, [string]$Version, [string[]]$ExpectedFragments) {
    $problems = @(& $checker -Hosts $Hosts -NodeVersionFile $Version)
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

try {
    $f = New-Fixture 'pinned' '26' @{
        'a' = "# frontend`nFROM --platform=`$BUILDPLATFORM node:26-trixie-slim@sha256:$digest AS frontend`n"
    }
    Assert-Problems 'a pinned Node image has no problems' $f.Hosts $f.Version @()

    $f = New-Fixture 'other-major' '26' @{
        'a' = "FROM scratch`nFROM node:24-trixie-slim@sha256:$digest AS frontend`n"
    }
    Assert-Problems 'another major is reported' $f.Hosts $f.Version @(
        'Dockerfile:2: names node:24'
    )

    $f = New-Fixture 'no-digest' '26' @{
        'a' = "FROM node:26-trixie-slim AS frontend`n"
    }
    Assert-Problems 'a Node image without a digest is reported' $f.Hosts $f.Version @(
        'Dockerfile:1: names node:26-trixie-slim;'
    )

    $f = New-Fixture 'no-node' '26' @{
        'a' = "FROM mcr.microsoft.com/dotnet/sdk:10.0-noble@sha256:$digest AS build`nFROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base`n"
    }
    Assert-Problems 'a Dockerfile with no Node image has no problems' $f.Hosts $f.Version @()

    $f = New-Fixture 'bad-version' 'lts' @{
        'a' = "FROM node:24-trixie-slim@sha256:$digest`n"
    }
    Assert-Problems 'a .node-version that is not a major is reported' $f.Hosts $f.Version @(
        "holds 'lts', not a Node major"
    )

    $f = New-Fixture 'ordered' '26' @{
        'b' = "FROM node:24-trixie-slim@sha256:$digest`n"
        'a' = "FROM node:25-trixie-slim@sha256:$digest`n"
    }
    Assert-Problems 'problems are reported by folder in ordinal order' $f.Hosts $f.Version @(
        'hosts/a/Dockerfile:1: names node:25',
        'hosts/b/Dockerfile:1: names node:24'
    )

    $f = New-Fixture 'empty' '26' @{}
    Assert-Problems 'a hosts folder with no Dockerfile is reported' $f.Hosts $f.Version @(
        'hosts: holds no host folder with a Dockerfile'
    )

    $f = New-Fixture 'other-digits' "$([char]0x0662)$([char]0x0666)" @{
        'a' = "FROM node:26-trixie-slim@sha256:$digest`n"
    }
    Assert-Problems 'a .node-version in other digits is reported' $f.Hosts $f.Version @(
        'not a Node major'
    )

    $f = New-Fixture 'lower-case' '26' @{
        'a' = "from node:24-trixie-slim@sha256:$digest`n"
    }
    Assert-Problems 'a lower-case FROM is read' $f.Hosts $f.Version @(
        'Dockerfile:1: names node:24'
    )

    $f = New-Fixture 'crlf' "26`r" @{ 'a' = "# frontend`r`nFROM node:26-trixie-slim@sha256:$digest AS frontend`r`n" }
    Assert-Problems 'a Dockerfile and a .node-version with CRLF line endings are read' $f.Hosts $f.Version @()

    $f = New-Fixture 'crlf-other-major' '26' @{ 'a' = "FROM scratch`r`nFROM node:24-trixie-slim@sha256:$digest`r`n" }
    Assert-Problems 'a CRLF Dockerfile line is reported without its line break' $f.Hosts $f.Version @("Dockerfile:2: names node:24-trixie-slim@sha256:$digest;")

    Assert-Problems 'the repository hosts have no problems' `
        (Join-Path $PSScriptRoot '..' '..' 'hosts') `
        (Join-Path $PSScriptRoot '..' '..' 'frontend' '.node-version') @()

    Write-Host "$testCount node-image-pins checks passed."
}
finally {
    if (Test-Path -LiteralPath $fixtureRoot) {
        Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
    }
}
