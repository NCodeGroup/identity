#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Installs the Node.js major frontend/.node-version pins in the dev container, then the pinned pnpm and the frontend
    packages through build/frontend-install.ps1.

.DESCRIPTION
    .devcontainer/devcontainer.json runs it once, when the container is created, after
    .template/Initialize-DevContainer.ps1. It is Linux-only.

    Takes the newest release of the pinned Node.js major from https://nodejs.org/dist/index.json and installs nothing
    unless the archive's SHA-256 equals the one in that release's SHASUMS256.txt. The release is extracted to
    ~/.node/<version>, and ~/.node/current links to it. A Node.js of the pinned major that is already on PATH or in
    ~/.node/current is kept.

    Then runs build/frontend-install.ps1, which installs the pnpm version frontend/package.json pins and the frontend
    packages with a frozen lockfile.

.EXAMPLE
    ./build/Initialize-DevContainerFrontend.ps1
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

if (-not $IsLinux) {
    throw 'This script installs Node.js for the Linux dev container; on another system use build/frontend-install.ps1 with NVS.'
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$major = [int] ((Get-Content -LiteralPath (Join-Path $repoRoot 'frontend/.node-version') -Raw).Trim().TrimStart('v') -split '\.')[0]

$nodeRoot = Join-Path $HOME '.node'
$nodeBin = Join-Path $nodeRoot 'current/bin'
$env:PATH = $nodeBin + [IO.Path]::PathSeparator + $env:PATH

# Returns the major of the Node.js on PATH, or $null when there is none.
function Get-InstalledNodeMajor {
    if (-not (Get-Command node -ErrorAction SilentlyContinue)) {
        return $null
    }

    return [int] ((node --version).Trim().TrimStart('v') -split '\.')[0]
}

# Returns the SHA-256 that SHASUMS256.txt gives for the named archive.
function Get-ExpectedHash {
    param([Parameter(Mandatory)][string] $SumsPath, [Parameter(Mandatory)][string] $ArchiveName)

    $line = @(Get-Content -LiteralPath $SumsPath | Where-Object { $_ -match "\s$([regex]::Escape($ArchiveName))$" })[0]
    if (-not $line) {
        throw "SHASUMS256.txt has no line for $ArchiveName; nothing was installed."
    }

    return ($line -split '\s+')[0]
}

# Downloads the newest release of the Node.js major, checks its SHA-256, extracts it to ~/.node/<version> and links
# ~/.node/current to it.
function Install-Node([int] $Major) {
    $index = Invoke-RestMethod 'https://nodejs.org/dist/index.json'
    $release = $index | Where-Object { ($_.version.TrimStart('v') -split '\.')[0] -eq "$Major" } | Select-Object -First 1
    if (-not $release) {
        throw "No Node.js $Major release found."
    }
    $v = $release.version
    $arch = switch ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture) {
        'X64' { 'x64' }
        'Arm64' { 'arm64' }
        default { throw "Node.js has no Linux archive for $_." }
    }
    $name = "node-$v-linux-$arch"
    $download = Join-Path ([IO.Path]::GetTempPath()) "node-$([guid]::NewGuid().ToString('N'))"
    try {
        New-Item -ItemType Directory -Force -Path $download | Out-Null
        $archive = Join-Path $download "$name.tar.gz"
        $sums = Join-Path $download 'SHASUMS256.txt'
        Invoke-WebRequest -Uri "https://nodejs.org/dist/$v/$name.tar.gz" -OutFile $archive
        Invoke-WebRequest -Uri "https://nodejs.org/dist/$v/SHASUMS256.txt" -OutFile $sums
        $expected = Get-ExpectedHash -SumsPath $sums -ArchiveName "$name.tar.gz"
        if ((Get-FileHash -Algorithm SHA256 -LiteralPath $archive).Hash -ne $expected) {
            throw "$name.tar.gz doesn't match the SHA-256 in SHASUMS256.txt; nothing was installed."
        }
        New-Item -ItemType Directory -Force -Path $nodeRoot | Out-Null
        tar -xzf $archive -C $nodeRoot
        if ($LASTEXITCODE) { throw "tar -xzf $name.tar.gz failed with exit code $LASTEXITCODE." }
        $target = Join-Path $nodeRoot $v
        if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
        Move-Item -LiteralPath (Join-Path $nodeRoot $name) -Destination $target
        New-Item -ItemType SymbolicLink -Force -Path (Join-Path $nodeRoot 'current') -Target $target | Out-Null
        Write-Host "Installed Node.js $v in $target"
    }
    finally {
        if (Test-Path -LiteralPath $download) { Remove-Item -LiteralPath $download -Recurse -Force }
    }
}

if ((Get-InstalledNodeMajor) -ne $major) {
    Install-Node $major
}

& (Join-Path $PSScriptRoot 'frontend-install.ps1')
if ($LASTEXITCODE) { exit $LASTEXITCODE }
