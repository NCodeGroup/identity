#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks a built container image's configuration against the contract its Dockerfile's check names.

.DESCRIPTION
    Each host Dockerfile's check, Dockerfile.test.ps1 beside it, runs this script against an image that
    project-template's Container image check or publish-image.yml built (project-template ADR-0073, ADR-1248). It reads
    the image with docker image inspect and outputs one string per problem, and nothing when the image keeps the
    contract.

    The problems:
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
    The exact NAME=value entries the image's environment holds.

.PARAMETER Labels
    The exact name=value entries the image's labels hold.

.PARAMETER Ports
    The ports the image exposes, and no others. Defaults to 8443/tcp (ADR-1504).

.PARAMETER Docker
    The command that inspects the image. The fixture tests pass a stand-in script.

.EXAMPLE
    ./build/image-contract.ps1 -Image ncode-identity-directory:ci -Platform linux/amd64 -Environment 'ASPNETCORE_URLS=https://+:8443' -Labels 'org.opencontainers.image.licenses=Apache-2.0'
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Image,
    [Parameter(Mandatory)][string]$Platform,
    [string[]]$Environment = @(),
    [string[]]$Labels = @(),
    [string[]]$Ports = @('8443/tcp'),
    [string]$Docker = 'docker'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Get-Field([object]$Object, [string]$Name) {
    if ($null -eq $Object) {
        return $null
    }

    $property = $Object.PSObject.Properties[$Name]
    if ($null -eq $property) {
        return $null
    }

    return $property.Value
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
foreach ($entry in $Environment) {
    if ($environmentEntries -cnotcontains $entry) {
        "$Image doesn't set $entry."
    }
}

$exposed = Get-Field $config 'ExposedPorts'
[string[]]$actualPorts = @(if ($null -ne $exposed) { $exposed.PSObject.Properties | ForEach-Object { $_.Name } })
[Array]::Sort($actualPorts, [StringComparer]::Ordinal)
[string[]]$wantedPorts = @($Ports)
[Array]::Sort($wantedPorts, [StringComparer]::Ordinal)
if (($actualPorts -join ', ') -cne ($wantedPorts -join ', ')) {
    $actualText = if ($actualPorts.Count -eq 0) { 'no port' } else { $actualPorts -join ', ' }
    "$Image exposes $actualText, not only $($wantedPorts -join ', ')."
}

$imageLabels = Get-Field $config 'Labels'
foreach ($entry in $Labels) {
    $separator = $entry.IndexOf('=', [StringComparison]::Ordinal)
    $name = if ($separator -lt 0) { $entry } else { $entry.Substring(0, $separator) }
    $value = if ($separator -lt 0) { '' } else { $entry.Substring($separator + 1) }
    $actual = Get-Field $imageLabels $name
    if ($null -eq $actual -or "$actual" -cne $value) {
        "$Image doesn't carry the label $entry."
    }
}
