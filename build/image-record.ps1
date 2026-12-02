#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks that a release's image.json records the host, console and directory images at its version for each platform.

.DESCRIPTION
    project-template's publish-image.yml records every image it publishes in the release's image.json (project-template
    ADR-0073). Each chart's appVersion names the images, so publish-charts-and-openapi.yml publishes the charts only for
    a release whose record holds every image at its version for both platforms (ADR-1505).

    Outputs one string per problem, and nothing when clean:
    - an image.json that can't be read, or that has no images list;
    - an image the record doesn't list, or lists more than once;
    - an image recorded at another version, or with a digest that isn't a sha256 digest;
    - a platform an image doesn't record, or records with a digest that isn't a sha256 digest.

.PARAMETER Record
    The path of the release's image.json.

.PARAMETER Version
    The release version every image must be recorded at.

.PARAMETER Images
    The full names of the images the record must list. Defaults to the host, management console and directory images.

.PARAMETER Platforms
    The platforms each image must record. Defaults to linux/amd64 and linux/arm64.

.EXAMPLE
    ./build/image-record.ps1 -Record image.json -Version 0.1.0
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Record,
    [Parameter(Mandatory)][string]$Version,
    [string[]]$Images = @(
        'ghcr.io/ncodegroup/ncode-identity-host',
        'ghcr.io/ncodegroup/ncode-identity-management-console',
        'ghcr.io/ncodegroup/ncode-identity-directory'
    ),
    [string[]]$Platforms = @('linux/amd64', 'linux/arm64')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$name = Split-Path -Leaf $Record
$digestPattern = '^sha256:[0-9a-f]{64}\z'

# Reads a property that may be missing; $null when the value has no such property.
function Get-Field([object]$Value, [string]$PropertyName) {
    if ($null -eq $Value -or $Value -isnot [System.Management.Automation.PSCustomObject]) {
        return $null
    }
    $property = $Value.PSObject.Properties[$PropertyName]
    if ($null -eq $property) {
        return $null
    }
    return $property.Value
}

try {
    $json = Get-Content -LiteralPath $Record -Raw | ConvertFrom-Json -NoEnumerate
}
catch {
    "${name}: can't be read: $($_.Exception.Message)"
    return
}

$list = Get-Field $json 'images'
$entries = @($list)
if ($null -eq $list -or $list -isnot [array] -or $entries.Count -eq 0 -or @($entries | Where-Object { $_ -isnot [System.Management.Automation.PSCustomObject] }).Count -gt 0) {
    "${name}: has no images list."
    return
}

foreach ($image in $Images) {
    $matching = @($entries | Where-Object { (Get-Field $_ 'image') -ceq $image })
    if ($matching.Count -eq 0) {
        "${name}: records no ${image}."
        continue
    }
    if ($matching.Count -gt 1) {
        "${name}: records ${image} more than once."
        continue
    }

    $entry = $matching[0]
    $tag = Get-Field $entry 'tag'
    if ($tag -isnot [string] -or $tag -cne $Version) {
        "${image}: is recorded at '$tag', not ${Version}."
    }
    $digest = Get-Field $entry 'digest'
    if ($digest -isnot [string] -or $digest -cnotmatch $digestPattern) {
        "${image}: has the digest '$digest', not a sha256 digest."
    }

    $items = @(Get-Field $entry 'platforms')
    foreach ($platform in $Platforms) {
        $item = @($items | Where-Object { (Get-Field $_ 'platform') -ceq $platform }) | Select-Object -First 1
        if ($null -eq $item) {
            "${image}: records no ${platform} image."
            continue
        }
        $platformDigest = Get-Field $item 'digest'
        if ($platformDigest -isnot [string] -or $platformDigest -cnotmatch $digestPattern) {
            "${image} for ${platform}: has the digest '$platformDigest', not a sha256 digest."
        }
    }
}
