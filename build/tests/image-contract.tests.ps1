#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks build/image-contract.ps1 against stand-in image inspections.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$checker = Join-Path $PSScriptRoot '..' 'image-contract.ps1'
$fixtureRoot = Join-Path ([System.IO.Path]::GetTempPath()) "identity-image-contract-$([guid]::NewGuid().ToString('N'))"
$testCount = 0
$standIn = Join-Path $fixtureRoot 'docker.ps1'

# Writes the stand-in's exit code and inspection. It starts from a conforming image; Os and Architecture change the image
# and every other key changes its Config.
function Set-Inspect([hashtable]$Changes, [int]$ExitCode = 0) {
    $image = [ordered]@{
        Os           = 'linux'
        Architecture = 'amd64'
        Config       = [ordered]@{
            User         = '1654'
            Env          = @('PATH=/usr/bin', 'A=1', 'B=two')
            ExposedPorts = [ordered]@{ '8443/tcp' = @{} }
            Labels       = [ordered]@{
                'org.opencontainers.image.title'    = 'example'
                'org.opencontainers.image.licenses' = 'Apache-2.0'
            }
        }
    }
    foreach ($key in $Changes.Keys) {
        if ($key -ceq 'Os' -or $key -ceq 'Architecture') {
            $image[$key] = $Changes[$key]
        }
        else {
            $image.Config[$key] = $Changes[$key]
        }
    }

    Set-Content -LiteralPath (Join-Path $fixtureRoot 'exit.txt') -Value $ExitCode
    Set-Content -LiteralPath (Join-Path $fixtureRoot 'inspect.json') -Value (ConvertTo-Json -InputObject @($image) -Depth 5)
}

function Assert-Problems(
    [string]$Name,
    [string[]]$ExpectedFragments,
    [string]$Contract = (Join-Path $fixtureRoot 'contract.psd1'),
    [switch]$NoInspection
) {
    $argumentsFile = Join-Path $fixtureRoot 'arguments.txt'
    if (Test-Path -LiteralPath $argumentsFile) {
        Remove-Item -LiteralPath $argumentsFile -Force
    }

    $problems = @(& $checker -Image 'example:ci' -Platform 'linux/amd64' -Contract $Contract -Environment 'B=two' `
            -Labels 'org.opencontainers.image.title=example' -Docker $standIn)
    if ($problems.Count -ne $ExpectedFragments.Count) {
        throw "Test '$Name' expected $($ExpectedFragments.Count) problem(s), got $($problems.Count): $($problems -join ' | ')"
    }
    for ($i = 0; $i -lt $ExpectedFragments.Count; $i++) {
        if (-not $problems[$i].Contains($ExpectedFragments[$i], [StringComparison]::Ordinal)) {
            throw "Test '$Name' expected problem $i to contain '$($ExpectedFragments[$i])', got '$($problems[$i])'."
        }
    }

    if ($NoInspection) {
        if (Test-Path -LiteralPath $argumentsFile) {
            throw "Test '$Name' expected the stand-in not to run, but it did."
        }
    }
    else {
        $arguments = (Get-Content -LiteralPath $argumentsFile -Raw).Trim()
        if ($arguments -cne 'image inspect example:ci') {
            throw "Test '$Name' expected the stand-in to get 'image inspect example:ci', got '$arguments'."
        }
    }

    $script:testCount++
    Write-Host "PASS: $Name"
}

try {
    $null = [System.IO.Directory]::CreateDirectory($fixtureRoot)
    Set-Content -LiteralPath $standIn -Value @(
        'Set-Content -LiteralPath (Join-Path $PSScriptRoot ''arguments.txt'') -Value ($args -join '' '')'
        '$code = [int](Get-Content -LiteralPath (Join-Path $PSScriptRoot ''exit.txt'') -Raw)'
        'if ($code) { exit $code }'
        'Get-Content -LiteralPath (Join-Path $PSScriptRoot ''inspect.json'') -Raw'
        'exit 0'
    )

    Set-Content -LiteralPath (Join-Path $fixtureRoot 'contract.psd1') -Value @(
        '@{'
        '    Environment = @(''A=1'')'
        '    Ports       = @(''8443/tcp'')'
        '    Labels      = @(''org.opencontainers.image.licenses=Apache-2.0'')'
        '}'
    )
    Set-Content -LiteralPath (Join-Path $fixtureRoot 'bad.psd1') -Value '@{ Environment = '
    Set-Content -LiteralPath (Join-Path $fixtureRoot 'noports.psd1') -Value '@{ Environment = @(); Labels = @() }'

    Set-Inspect @{}
    Assert-Problems 'a conforming image has no problems' @()

    Assert-Problems 'a contract file that cannot be read is reported' @("bad.psd1: can't be read: ") `
        -Contract (Join-Path $fixtureRoot 'bad.psd1') -NoInspection

    Assert-Problems 'a contract without a Ports list is reported' @('noports.psd1: has no Ports list.') `
        -Contract (Join-Path $fixtureRoot 'noports.psd1') -NoInspection

    Set-Inspect @{ User = '0' } 3
    Assert-Problems 'a failing inspection is reported' @('failed with exit code 3')

    Set-Inspect @{ Architecture = 'arm64' }
    Assert-Problems 'another architecture is reported' @('is linux/arm64, not linux/amd64')

    Set-Inspect @{ User = '0' }
    Assert-Problems 'the root user is reported' @('not a numeric non-root user id')

    Set-Inspect @{ User = 'app' }
    Assert-Problems 'a named user is reported' @('not a numeric non-root user id')

    Set-Inspect @{ Env = @('PATH=/usr/bin', 'B=three') }
    Assert-Problems 'missing and different environment entries are reported' @("doesn't set A=1", "doesn't set B=two")

    Set-Inspect @{ ExposedPorts = [ordered]@{ '8080/tcp' = @{}; '8443/tcp' = @{} } }
    Assert-Problems 'an extra port is reported' @('exposes 8080/tcp, 8443/tcp, not only 8443/tcp')

    Set-Inspect @{ ExposedPorts = $null }
    Assert-Problems 'no exposed port is reported' @('exposes no port, not only 8443/tcp')

    Set-Inspect @{ Labels = [ordered]@{ 'org.opencontainers.image.title' = 'other' } }
    Assert-Problems 'a different label value and a missing label are reported' @(
        'label org.opencontainers.image.licenses=Apache-2.0',
        'label org.opencontainers.image.title=example'
    )

    Set-Inspect @{ Labels = $null }
    Assert-Problems 'an image without labels is reported' @(
        'label org.opencontainers.image.licenses=Apache-2.0',
        'label org.opencontainers.image.title=example'
    )

    Set-Inspect @{ Architecture = 'arm64'; User = '0'; Env = @(); ExposedPorts = $null; Labels = $null }
    Assert-Problems 'every problem is reported in order' @(
        'is linux/arm64',
        'numeric non-root',
        "doesn't set A=1",
        "doesn't set B=two",
        'exposes no port',
        'label org.opencontainers.image.licenses=Apache-2.0',
        'label org.opencontainers.image.title=example'
    )

    Write-Host "$testCount image-contract checks passed."
}
finally {
    if (Test-Path -LiteralPath $fixtureRoot) {
        Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
    }
}
