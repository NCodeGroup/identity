#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Puts the Node.js release .node-version names on PATH in the current PowerShell session, and leaves its major in
    $nodeMajor and its version in $nodeVersion.

.DESCRIPTION
    Dot-source it, so that the PATH change and the two variables stay in the caller's session:
    build/frontend-install.ps1 does. It reads the Node major from .node-version at the repository root, then prepends to
    PATH the folder that holds node of the newest NVS install of that major, the folder the AppHost prepends too
    (ADR-1071, ADR-1152). That folder is <nvs home>/node/<version>/<binary subdirectory>, and versions compare
    numerically (22.9.0 < 22.22.2), never as strings. When there is no such install it dot-sources
    .template/Use-Node.ps1, the project template's selector, which puts the release on PATH through nvs and adds it when
    it is missing. It throws when the node on PATH is still not the pinned major, with a message that names
    ./.template/Initialize-Nvs.ps1. It defines no function, and the variables that outlive it are $nodeMajor,
    $nodeVersion and its parameters.

.PARAMETER RepositoryRoot
    The repository root, which holds .node-version and .template/Use-Node.ps1.

.PARAMETER NvsHome
    The nvs home. Defaults to $env:NVS_HOME when set, else $env:LOCALAPPDATA\nvs on Windows, else ~/.nvs, the home
    .template/Use-Node.ps1 reads.

.PARAMETER BinarySubdirectory
    The path, under an NVS version folder, of the folder that holds node. Defaults to the machine's architecture folder
    (x64, arm64 or x86) on Windows and its bin folder elsewhere; for any other architecture no NVS install is looked up.

.EXAMPLE
    . ./build/Use-PinnedNode.ps1 -RepositoryRoot (Get-Location)
#>
param(
    [Parameter(Mandatory)][string] $RepositoryRoot,
    [string] $NvsHome,
    [string] $BinarySubdirectory
)

# Returns the major of a Node version string ("26", "26.12.0", or "v26.12.0").
$pinnedGetMajor = { param([string] $Version) [int] ($Version.Trim().TrimStart('v') -split '\.')[0] }

$nodeMajor = & $pinnedGetMajor (Get-Content -LiteralPath (Join-Path $RepositoryRoot '.node-version') -Raw)

$pinnedNvsHome = if ($NvsHome) { $NvsHome }
elseif ($env:NVS_HOME) { $env:NVS_HOME }
elseif ($IsWindows) { Join-Path $env:LOCALAPPDATA 'nvs' }
else { Join-Path $HOME '.nvs' }

$pinnedBinarySubdirectory = $BinarySubdirectory
if (-not $pinnedBinarySubdirectory) {
    $pinnedArchitecture = switch ([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture) {
        X64 { 'x64' }
        Arm64 { 'arm64' }
        X86 { 'x86' }
        default { $null }
    }
    if ($pinnedArchitecture) {
        $pinnedBinarySubdirectory = if ($IsWindows) { $pinnedArchitecture } else { Join-Path $pinnedArchitecture 'bin' }
    }
}

# The newest NVS install of the pinned major is the folder the AppHost prepends, so pnpm goes beside it. Without one,
# the project template's selector puts the .node-version release on PATH through nvs, adding it when it is missing.
$pinnedNodeDirectory = $null
if ($pinnedBinarySubdirectory) {
    $pinnedInstalls = @(
        Get-ChildItem -LiteralPath (Join-Path $pinnedNvsHome 'node') -Directory -Filter "$nodeMajor.*" `
            -ErrorAction SilentlyContinue |
            ForEach-Object {
                $pinnedVersion = $null
                if ([version]::TryParse($_.Name, [ref] $pinnedVersion) -and $pinnedVersion.Major -eq $nodeMajor) {
                    [pscustomobject] @{
                        Version = $pinnedVersion
                        Directory = Join-Path $_.FullName $pinnedBinarySubdirectory
                    }
                }
            } |
            Where-Object { Test-Path -LiteralPath $_.Directory } |
            Sort-Object -Property Version -Descending
    )
    if ($pinnedInstalls.Count -gt 0) {
        $pinnedNodeDirectory = $pinnedInstalls[0].Directory
    }
}

if ($pinnedNodeDirectory) {
    $env:PATH = $pinnedNodeDirectory + [IO.Path]::PathSeparator + $env:PATH
}
else {
    $pinnedErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        . (Join-Path $RepositoryRoot '.template' 'Use-Node.ps1')
    }
    finally {
        $ErrorActionPreference = $pinnedErrorAction
    }
}

$nodeVersion = if (Get-Command node -ErrorAction SilentlyContinue) { node --version }
if (-not $nodeVersion -or (& $pinnedGetMajor $nodeVersion) -ne $nodeMajor) {
    $pinnedFound = if ($nodeVersion) { "'node' on PATH is $nodeVersion" } else { "'node' is not on PATH" }
    throw ("Node.js $nodeMajor (pinned in .node-version) was not found; $pinnedFound. Run " +
        "./.template/Initialize-Nvs.ps1, which sets up nvs and installs that release, then re-run this script.")
}

Remove-Variable -Name pinnedGetMajor, pinnedNvsHome, pinnedBinarySubdirectory, pinnedArchitecture, pinnedInstalls,
    pinnedVersion, pinnedNodeDirectory, pinnedErrorAction, pinnedFound -ErrorAction Ignore
