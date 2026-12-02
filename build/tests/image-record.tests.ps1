#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks build/image-record.ps1 against fixture image.json files.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$checker = Join-Path $PSScriptRoot '..' 'image-record.ps1'
$fixtureRoot = Join-Path ([System.IO.Path]::GetTempPath()) "identity-image-record-$([guid]::NewGuid().ToString('N'))"
$testCount = 0

# Writes an image.json with the given text under a named fixture folder and returns its path.
function New-Fixture([string]$Name, [string]$Text) {
    $folder = Join-Path $fixtureRoot $Name
    $null = [System.IO.Directory]::CreateDirectory($folder)
    $path = Join-Path $folder 'image.json'
    Set-Content -LiteralPath $path -Value $Text -NoNewline
    return $path
}

function Assert-Problems([string]$Name, [string]$Path, [string[]]$ExpectedFragments) {
    $problems = @(& $checker -Record $Path -Version '0.1.0')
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

# One image's entry as the record job of publish-image.yml writes it.
function New-Entry([string]$Image, [string]$Tag, [string]$Digest, [string[]]$PlatformNames, [string]$PlatformDigestSuffix = '') {
    $platforms = @(foreach ($platform in $PlatformNames) {
        $platformDigest = 'sha256:' + ([string]($PlatformNames.IndexOf($platform) + 1)) * 64 + $(if ($platform -ceq 'linux/amd64') { $PlatformDigestSuffix } else { '' })
        "{ `"platform`": `"$platform`", `"digest`": `"$platformDigest`" }"
    })
    return "{ `"image`": `"$Image`", `"tag`": `"$Tag`", `"digest`": `"$Digest`", `"platforms`": [ $($platforms -join ', ') ] }"
}

$both = @('linux/amd64', 'linux/arm64')
$hostImage = 'ghcr.io/ncodegroup/ncode-identity-host'
$consoleImage = 'ghcr.io/ncodegroup/ncode-identity-management-console'
$directoryImage = 'ghcr.io/ncodegroup/ncode-identity-directory'
$goodDigest = 'sha256:' + 'a' * 64

function New-Record([string[]]$Entries) {
    return "{ `"images`": [ $($Entries -join ', ') ] }"
}

$hostEntry = New-Entry $hostImage '0.1.0' $goodDigest $both
$consoleEntry = New-Entry $consoleImage '0.1.0' $goodDigest $both
$directoryEntry = New-Entry $directoryImage '0.1.0' $goodDigest $both

try {
    $path = New-Fixture 'complete' (New-Record @($hostEntry, $consoleEntry, $directoryEntry))
    Assert-Problems 'a complete record has no problems' $path @()

    $path = New-Fixture 'missing-image' (New-Record @($hostEntry, $consoleEntry))
    Assert-Problems 'a missing image is reported' $path @('records no ghcr.io/ncodegroup/ncode-identity-directory')

    $path = New-Fixture 'other-version' (New-Record @((New-Entry $hostImage '0.0.9' $goodDigest $both), $consoleEntry, $directoryEntry))
    Assert-Problems 'an image at another version is reported' $path @("is recorded at '0.0.9', not 0.1.0")

    $path = New-Fixture 'bad-digest' (New-Record @($hostEntry, (New-Entry $consoleImage '0.1.0' 'sha512:abc' $both), $directoryEntry))
    Assert-Problems "an index digest that isn't sha256 is reported" $path @('not a sha256 digest')

    $path = New-Fixture 'missing-platform' (New-Record @((New-Entry $hostImage '0.1.0' $goodDigest @('linux/amd64')), $consoleEntry, $directoryEntry))
    Assert-Problems 'a missing platform is reported' $path @('records no linux/arm64 image')

    $path = New-Fixture 'line-break-digest' (New-Record @((New-Entry $hostImage '0.1.0' $goodDigest $both '\n'), $consoleEntry, $directoryEntry))
    Assert-Problems 'a platform digest ending in a line break is reported' $path @('ncode-identity-host for linux/amd64: has the digest')

    $path = New-Fixture 'twice' (New-Record @($hostEntry, $hostEntry, $consoleEntry, $directoryEntry))
    Assert-Problems 'an image recorded twice is reported' $path @('records ghcr.io/ncodegroup/ncode-identity-host more than once')

    $path = New-Fixture 'not-json' '{ "images": '
    Assert-Problems "a record that isn't JSON is reported" $path @("image.json: can't be read:")

    $path = New-Fixture 'no-images' '{}'
    Assert-Problems 'a record without an images list is reported' $path @('image.json: has no images list')

    Write-Host "$testCount image-record checks passed."
}
finally {
    if (Test-Path -LiteralPath $fixtureRoot) {
        Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
    }
}
