#!/usr/bin/env pwsh
#requires -version 7.4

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
    ~/.node/current is kept. A request gives up after 30 seconds without an answer, or 60 seconds without more of a
    download. A failed one is tried twice more, after 5 and then 10 seconds, or after the Retry-After a 429 or 503
    gives, up to 60 seconds, each plus up to a second at random so that clients don't retry in step; a client error
    (4xx) other than 408 or 429 fails at once. Needs PowerShell 7.4 or later.

    NVS isn't used here: build/frontend-install.ps1 finds an NVS install only through %LOCALAPPDATA%, which Linux lacks
    (ADR-1152 says any other version manager works once a node of the pinned major is on PATH), and the nodejs.org
    archive is checked against its published SHA-256 without installing a second tool.

    ~/.node/current/bin is the directory remoteEnv.PATH in .devcontainer/devcontainer.json names, so the two stay equal.

    Then runs build/frontend-install.ps1, which installs the pnpm version frontend/package.json pins and the frontend
    packages with a frozen lockfile.

.PARAMETER DistUrl
    The root of the Node.js distribution, which holds index.json and a folder for each release. A parameter so that a
    test can serve a fixture. Defaults to https://nodejs.org/dist.

.EXAMPLE
    ./build/Initialize-DevContainerFrontend.ps1
#>
[CmdletBinding()]
param(
    [string] $DistUrl = 'https://nodejs.org/dist'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

if (-not $IsLinux) {
    throw 'This script installs Node.js for the Linux dev container; on another system use build/frontend-install.ps1 with NVS.'
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$major = [int] ((Get-Content -LiteralPath (Join-Path $repoRoot 'frontend/.node-version') -Raw).Trim().TrimStart('v') -split '\.')[0]

$dist = $DistUrl.TrimEnd('/')
$nodeRoot = Join-Path $HOME '.node'
$currentName = 'current'
$nodeBin = Join-Path $nodeRoot "$currentName/bin"
$env:PATH = $nodeBin + [IO.Path]::PathSeparator + $env:PATH

# Invoke-NodeRequest's limits: the seconds a request waits for an answer and for each next part of a download, the
# tries it makes, the back-off base, which it multiplies by the tries made, and the longest wait between tries.
$connectionTimeoutSeconds = 30
$operationTimeoutSeconds = 60
$maxAttempts = 3
$retryDelaySeconds = 5
$maxRetryDelaySeconds = 60

# Reads JSON, or downloads a file to OutFile, waiting at most $connectionTimeoutSeconds for an answer and
# $operationTimeoutSeconds for each next part of a download, so a download that stalls partway fails too. Makes up to
# $maxAttempts tries, but stops at a client error (4xx) other than a request timeout (408) or a rate limit (429).
# Between tries it waits the Retry-After a 429 or 503 gives, in seconds or as a date, or else $retryDelaySeconds times
# the tries made; at most $maxRetryDelaySeconds, plus up to a second at random, so that clients that failed together
# don't retry together.
function Invoke-NodeRequest([string] $Uri, [string] $OutFile) {
    $timeouts = @{ ConnectionTimeoutSeconds = $connectionTimeoutSeconds; OperationTimeoutSeconds = $operationTimeoutSeconds }
    for ($attempt = 1; ; $attempt++) {
        try {
            if ($OutFile) { return Invoke-WebRequest -Uri $Uri -OutFile $OutFile @timeouts }
            return Invoke-RestMethod -Uri $Uri @timeouts
        }
        catch {
            $response = $_.Exception.PSObject.Properties['Response']?.Value
            $status = if ($response) { [int] $response.StatusCode } else { 0 }
            if ($attempt -ge $maxAttempts -or ($status -ge 400 -and $status -lt 500 -and $status -notin 408, 429)) { throw }
            $retryAfter = if ($status -in 429, 503) { $response.Headers.RetryAfter }
            $delay = if ($null -ne ${retryAfter}?.Delta) {
                $retryAfter.Delta.TotalSeconds
            }
            elseif ($null -ne ${retryAfter}?.Date) {
                ($retryAfter.Date - [DateTimeOffset]::UtcNow).TotalSeconds
            }
            else {
                $retryDelaySeconds * $attempt
            }
            $delay = [Math]::Clamp($delay, 0, $maxRetryDelaySeconds)
            Start-Sleep -Milliseconds ([int] (1000 * $delay) + (Get-Random -Maximum 1000))
        }
    }
}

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

    $line = Get-Content -LiteralPath $SumsPath |
        Where-Object { $_ -cmatch "\s$([regex]::Escape($ArchiveName))\z" } |
        Select-Object -First 1
    if (-not $line) {
        throw "SHASUMS256.txt has no line for $ArchiveName; nothing was installed."
    }

    return ($line -split '\s+')[0]
}

# Returns the newest release of the Node.js major that the distribution lists, with the name of its Linux archive for
# this machine, without the extension.
function Get-NodeRelease([int] $Major) {
    $index = Invoke-NodeRequest "$dist/index.json"
    $release = $index | Where-Object { ($_.version.TrimStart('v') -split '\.')[0] -eq "$Major" } | Select-Object -First 1
    if (-not $release) {
        throw "No Node.js $Major release found."
    }
    $arch = switch ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture) {
        'X64' { 'x64' }
        'Arm64' { 'arm64' }
        default { throw "Node.js has no Linux archive for $_." }
    }
    return [pscustomobject] @{ Version = $release.version; Name = "node-$($release.version)-linux-$arch" }
}

# Downloads the newest release of the Node.js major, checks its SHA-256, extracts it to ~/.node/<version> and links
# ~/.node/current to it.
function Install-Node([int] $Major) {
    $release = Get-NodeRelease $Major
    $v = $release.Version
    $name = $release.Name
    $download = Join-Path ([IO.Path]::GetTempPath()) "node-$([guid]::NewGuid().ToString('N'))"
    try {
        New-Item -ItemType Directory -Force -Path $download | Out-Null
        $archive = Join-Path $download "$name.tar.gz"
        $sums = Join-Path $download 'SHASUMS256.txt'
        Invoke-NodeRequest "$dist/$v/$name.tar.gz" $archive
        Invoke-NodeRequest "$dist/$v/SHASUMS256.txt" $sums
        $expected = Get-ExpectedHash -SumsPath $sums -ArchiveName "$name.tar.gz"
        if ((Get-FileHash -Algorithm SHA256 -LiteralPath $archive).Hash -ne $expected) {
            throw "$name.tar.gz doesn't match the SHA-256 in SHASUMS256.txt; nothing was installed."
        }
        New-Item -ItemType Directory -Force -Path $nodeRoot | Out-Null
        $extracted = Join-Path $nodeRoot $name
        if (Test-Path -LiteralPath $extracted) { Remove-Item -LiteralPath $extracted -Recurse -Force }
        tar -xzf $archive -C $nodeRoot
        if ($LASTEXITCODE) { throw "tar -xzf $name.tar.gz failed with exit code $LASTEXITCODE." }
        $target = Join-Path $nodeRoot $v
        if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
        Move-Item -LiteralPath $extracted -Destination $target
        $link = Join-Path $nodeRoot $currentName
        if (Get-Item -LiteralPath $link -Force -ErrorAction SilentlyContinue) { Remove-Item -LiteralPath $link -Force }
        New-Item -ItemType SymbolicLink -Force -Path $link -Target $target | Out-Null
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
