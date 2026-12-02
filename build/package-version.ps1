#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Prints the version of the packages a full Definition of Done packed, after checking it is the one the release's tag
    names.
.DESCRIPTION
    Nerdbank.GitVersioning versions the family's packages in lockstep from version.json, so every package in
    artifacts/packages must carry the same version. The Publish packages workflow publishes a release's packages, so
    that version must be the one the release's tag names, and the tag and the packages on nuget.org never disagree
    (ADR-1302).
.PARAMETER PackagesPath
    The folder of the packed .nupkg files. Defaults to artifacts/packages.
.PARAMETER Tag
    The release's tag, such as v0.1.0.
.EXAMPLE
    ./build/package-version.ps1 -Tag v0.1.0
#>
[CmdletBinding()]
param(
    [string]$PackagesPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts/packages'),
    [Parameter(Mandatory)][string]$Tag
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Read-PackageVersion([string]$Path) {
    $archive = [System.IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $entry = $archive.Entries | Where-Object { $_.FullName -notlike '*/*' -and $_.Name -like '*.nuspec' } |
            Select-Object -First 1
        if ($null -eq $entry) {
            throw "${Path}: the package has no .nuspec."
        }

        $reader = [System.IO.StreamReader]::new($entry.Open())
        try {
            [xml]$nuspec = $reader.ReadToEnd()
        }
        finally {
            $reader.Dispose()
        }

        return $nuspec.package.metadata.version
    }
    finally {
        $archive.Dispose()
    }
}

$packages = @(Get-ChildItem -Path $PackagesPath -Filter '*.nupkg' -File -ErrorAction SilentlyContinue)
if ($packages.Count -eq 0) {
    throw "No packages in ${PackagesPath}: run the full ./build/dod.ps1, which packs them."
}

$versions = @($packages | ForEach-Object { Read-PackageVersion $_.FullName } | Sort-Object -Unique)
if ($versions.Count -ne 1) {
    throw "The packages carry more than one version ($($versions -join ', ')); they are versioned in lockstep."
}

$version = $versions[0]
if ($Tag -cne "v$version") {
    throw "The tag $Tag does not name the packed version $version."
}

$version
