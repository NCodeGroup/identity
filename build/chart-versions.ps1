#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks that each chart's version and appVersion are the release version version.json holds.

.DESCRIPTION
    A release's tagged commit holds the release's version in version.json, and each chart pins its images to its
    appVersion, so both charts name that version as version and appVersion (ADR-1505). The release workflow passes
    -Version with the tag's version.

    Outputs one string per problem, and nothing when clean:
    - a version.json that can't be read or holds no version, when -Version is not given;
    - a chart's Chart.yaml with no version or appVersion line;
    - a chart's version or appVersion that isn't the release version.

.PARAMETER Charts
    The folder that holds the chart folders. Defaults to charts under the repository root.

.PARAMETER VersionFile
    The file that holds the release version. Defaults to version.json under the repository root.

.PARAMETER Version
    The release version the charts must name. Defaults to the version in the version file.

.EXAMPLE
    ./build/chart-versions.ps1

.EXAMPLE
    ./build/chart-versions.ps1 -Version 0.1.0
#>
[CmdletBinding()]
param(
    [string]$Charts = (Join-Path (Split-Path -Parent $PSScriptRoot) 'charts'),
    [string]$VersionFile = (Join-Path (Split-Path -Parent $PSScriptRoot) 'version.json'),
    [string]$Version = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$problems = [System.Collections.Generic.List[string]]::new()
$base = Split-Path -Parent $Charts

function Get-RelativePath([string]$Path) {
    return [IO.Path]::GetRelativePath($base, $Path).Replace('\', '/')
}

# Reads a top-level scalar line of a Chart.yaml and removes one pair of surrounding quotes; $null when it has no line.
function Get-ChartValue([string[]]$Lines, [string]$Name) {
    foreach ($line in $Lines) {
        if ($line -match "^${Name}:\s*(.+?)\s*$") {
            $value = $Matches[1]
            if ($value.Length -ge 2 -and (($value.StartsWith('"') -and $value.EndsWith('"')) -or ($value.StartsWith("'") -and $value.EndsWith("'")))) {
                $value = $value.Substring(1, $value.Length - 2)
            }
            return $value
        }
    }
    return $null
}

$expected = $Version
if (-not $expected) {
    try {
        $json = Get-Content -LiteralPath $VersionFile -Raw | ConvertFrom-Json
        $property = $json.PSObject.Properties['version']
        if ($null -ne $property -and $property.Value) {
            $expected = [string]$property.Value
        }
    }
    catch {
        $expected = ''
    }
}

if (-not $expected) {
    "$(Get-RelativePath $VersionFile): holds no version."
    return
}

$folderNames = @(Get-ChildItem -LiteralPath $Charts -Directory | ForEach-Object { $_.Name })
[Array]::Sort($folderNames, [StringComparer]::Ordinal)

foreach ($folderName in $folderNames) {
    $chartFile = Join-Path $Charts $folderName 'Chart.yaml'
    if (-not (Test-Path -LiteralPath $chartFile -PathType Leaf)) {
        continue
    }

    $relative = Get-RelativePath $chartFile
    $lines = @(Get-Content -LiteralPath $chartFile)
    foreach ($name in @('version', 'appVersion')) {
        $value = Get-ChartValue $lines $name
        if ($null -eq $value) {
            $problems.Add("${relative}: has no $name line.")
        }
        elseif ($value -cne $expected) {
            $problems.Add("${relative}: $name is '$value', not $expected.")
        }
    }
}

$problems
