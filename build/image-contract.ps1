#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks a built container image's configuration against the contract its Dockerfile's check names.

.DESCRIPTION
    Each host Dockerfile's check, Dockerfile.test.ps1 beside it, runs this script against an image that
    project-template's Container image check or publish-image.yml built (project-template ADR-0073, ADR-1248). The
    script requires what every host image keeps, which build/image-contract.psd1 holds (the logging and TLS settings,
    the one port and the license label), and the entries and labels the image's check names. It reads the image with
    docker image inspect and outputs one string per problem, and nothing when the image keeps the contract.

    The problems:
    - the contract file can't be read, with the reason, or has no Environment, Ports or Labels list;
    - the docker command that inspects the image fails;
    - the image is built for another operating system or architecture than the platform;
    - the image doesn't run as a numeric non-root user;
    - the image doesn't set an environment entry the contract names;
    - the image exposes other ports than the contract names (ADR-1504);
    - the image doesn't carry a label the contract names.

.PARAMETER Image
    The built image's tag, such as ncode-identity-directory:ci.

.PARAMETER Platform
    The platform the image was built for: linux/amd64 or linux/arm64.

.PARAMETER Environment
    The exact NAME=value entries the image's environment holds beyond the contract's.

.PARAMETER Labels
    The exact name=value entries the image's labels hold beyond the contract's.

.PARAMETER Contract
    The data file that holds the contract every host image keeps. The fixture tests pass their own.

.PARAMETER Docker
    The command that inspects the image. The fixture tests pass a stand-in script.

.EXAMPLE
    ./build/image-contract.ps1 -Image ncode-identity-directory:ci -Platform linux/amd64 -Labels 'org.opencontainers.image.title=ncode-identity-directory'
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Image,
    [Parameter(Mandatory)][string]$Platform,
    [string[]]$Environment = @(),
    [string[]]$Labels = @(),
    [string]$Contract = (Join-Path $PSScriptRoot 'image-contract.psd1'),
    [string]$Docker = 'docker'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'script-helpers.ps1')

try {
    $shared = Import-PowerShellDataFile -LiteralPath $Contract
}
catch {
    "$(Split-Path -Leaf $Contract): can't be read: $($_.Exception.Message)"
    return
}

$incomplete = $false
foreach ($key in 'Environment', 'Ports', 'Labels') {
    if (-not $shared.ContainsKey($key)) {
        "$(Split-Path -Leaf $Contract): has no $key list."
        $incomplete = $true
    }
}
if ($incomplete) {
    return
}

$json = @(& $Docker image inspect $Image)
if ($LASTEXITCODE -ne 0) {
    "docker image inspect $Image failed with exit code $LASTEXITCODE."
    return
}

$inspected = @(($json -join "`n") | ConvertFrom-Json)
$config = Get-Field $inspected[0] 'Config'

$actualPlatform = "$(Get-Field $inspected[0] 'Os')/$(Get-Field $inspected[0] 'Architecture')"
if ($actualPlatform -cne $Platform) {
    "$Image is $actualPlatform, not $Platform."
}

$user = "$(Get-Field $config 'User')"
if ($user -cnotmatch '^[1-9][0-9]*\z') {
    "$Image runs as the user '$user', not a numeric non-root user id such as 1654."
}

$environmentEntries = @(Get-Field $config 'Env' | Where-Object { $null -ne $_ })
foreach ($entry in @($shared.Environment) + @($Environment)) {
    if ($environmentEntries -cnotcontains $entry) {
        "$Image doesn't set $entry."
    }
}

$exposed = Get-Field $config 'ExposedPorts'
[string[]]$actualPorts = @(if ($null -ne $exposed) { $exposed.PSObject.Properties | ForEach-Object { $_.Name } })
[Array]::Sort($actualPorts, [StringComparer]::Ordinal)
[string[]]$wantedPorts = @($shared.Ports)
[Array]::Sort($wantedPorts, [StringComparer]::Ordinal)
if (($actualPorts -join ', ') -cne ($wantedPorts -join ', ')) {
    $actualText = if ($actualPorts.Count -eq 0) { 'no port' } else { $actualPorts -join ', ' }
    "$Image exposes $actualText, not only $($wantedPorts -join ', ')."
}

$imageLabels = Get-Field $config 'Labels'
foreach ($entry in @($shared.Labels) + @($Labels)) {
    $separator = $entry.IndexOf('=', [StringComparison]::Ordinal)
    $name = if ($separator -lt 0) { $entry } else { $entry.Substring(0, $separator) }
    $value = if ($separator -lt 0) { '' } else { $entry.Substring($separator + 1) }
    $actual = Get-Field $imageLabels $name
    if ($null -eq $actual -or "$actual" -cne $value) {
        "$Image doesn't carry the label $entry."
    }
}
