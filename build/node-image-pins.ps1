#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks that each host Dockerfile's Node image pins the major frontend/.node-version names, by digest.

.DESCRIPTION
    A FROM line can't read a file, so a Dockerfile's Node major is a literal kept equal to the single pin in
    frontend/.node-version (ADR-1152, ADR-1248).

    Outputs one string per problem, and nothing when clean:
    - a frontend/.node-version that doesn't hold a Node major such as 26;
    - a Node image in a host Dockerfile's FROM line that isn't node:<major>-trixie-slim@sha256:<digest>;
    - a hosts folder with no host folder that holds a Dockerfile.

    A Dockerfile with no Node image has no problem.

.PARAMETER Hosts
    The folder that holds the host projects. Defaults to hosts under the repository root.

.PARAMETER NodeVersionFile
    The file that names the Node major. Defaults to frontend/.node-version under the repository root.

.EXAMPLE
    ./build/node-image-pins.ps1
#>
[CmdletBinding()]
param(
    [string]$Hosts = (Join-Path (Split-Path -Parent $PSScriptRoot) 'hosts'),
    [string]$NodeVersionFile = (Join-Path (Split-Path -Parent $PSScriptRoot) 'frontend' '.node-version')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$problems = [System.Collections.Generic.List[string]]::new()
$base = Split-Path -Parent $Hosts

function Get-RelativePath([string]$Path) {
    return [IO.Path]::GetRelativePath($base, $Path).Replace('\', '/')
}

$major = (Get-Content -LiteralPath $NodeVersionFile -Raw).Trim()
if ($major -cnotmatch '^[0-9]+\z') {
    "$(Get-RelativePath $NodeVersionFile): holds '$major', not a Node major such as 26."
    return
}

$folderNames = @(Get-ChildItem -LiteralPath $Hosts -Directory | ForEach-Object { $_.Name })
[Array]::Sort($folderNames, [StringComparer]::Ordinal)
$checked = 0

foreach ($folderName in $folderNames) {
    $dockerfile = Join-Path $Hosts $folderName 'Dockerfile'
    if (-not (Test-Path -LiteralPath $dockerfile -PathType Leaf)) {
        continue
    }

    $checked++
    $relative = Get-RelativePath $dockerfile
    $lines = @(Get-Content -LiteralPath $dockerfile)
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -inotmatch '^\s*FROM\s+(.*)\z') {
            continue
        }

        $tokens = @($Matches[1] -split '\s+' | Where-Object { $_ -ne '' -and -not $_.StartsWith('--', [StringComparison]::Ordinal) })
        if ($tokens.Count -eq 0) {
            continue
        }

        $image = $tokens[0]
        if ($image -cnotmatch '^(docker\.io/)?(library/)?node[:@]') {
            continue
        }

        if ($image -cnotmatch "^node:$major-trixie-slim@sha256:[0-9a-f]{64}\z") {
            $problems.Add("${relative}:$($i + 1): names $image; a Node stage names node:$major-trixie-slim@sha256:<digest>, the major frontend/.node-version pins.")
        }
    }
}

if ($checked -eq 0) {
    $problems.Add("$(Get-RelativePath $Hosts): holds no host folder with a Dockerfile.")
}

$problems
