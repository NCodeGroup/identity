#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks each host Dockerfile's image check against stand-in inspections, and that each Dockerfile sets what its check requires.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$fixtureRoot = Join-Path ([System.IO.Path]::GetTempPath()) "identity-dockerfile-checks-$([guid]::NewGuid().ToString('N'))"
$testCount = 0
$standIn = Join-Path $fixtureRoot 'docker.ps1'

$loggingAndHttps = @(
    'Logging__Console__FormatterName=json'
    'Logging__Console__FormatterOptions__UseUtcTimestamp=true'
    'Logging__Console__FormatterOptions__TimestampFormat=O'
    'ASPNETCORE_URLS=https://+:8443'
    'Kestrel__Certificates__Default__Path=/etc/ncode-identity/tls/tls.crt'
    'Kestrel__Certificates__Default__KeyPath=/etc/ncode-identity/tls/tls.key'
)
$hosts = [ordered]@{
    'NCode.Identity.OpenId.Host'                  = @{
        Title       = 'ncode-identity-host'
        Environment = @($loggingAndHttps) + @(
            'InteractiveAuthentication__BundleRootPath=/app/auth'
            'Setup__BundleRootPath=/app/setup'
        )
    }
    'NCode.Identity.ManagementConsole.Host'       = @{
        Title       = 'ncode-identity-management-console'
        Environment = @($loggingAndHttps) + @('ManagementConsole__BundleRootPath=/app/mgmt')
    }
    'NCode.Identity.OpenId.GlobalDirectory.Host'  = @{
        Title       = 'ncode-identity-directory'
        Environment = @($loggingAndHttps)
    }
}

# PowerShell's error view breaks a long message at spaces to fit the console and starts each continuation line with a
# '|' gutter, so a run's output is compared with any color codes and gutters removed and each whitespace run collapsed to
# one space.
function Get-ComparableText([string]$Text) {
    $plain = $Text -replace '\x1b\[[0-9;?]*[A-Za-z]', ''
    $joined = $plain -replace '(?m)^[ \t]*\|[ \t]?', ''
    return $joined -replace '\s+', ' '
}

function Set-Inspect([string]$Title, [string[]]$Environment) {
    $image = [ordered]@{
        Os           = 'linux'
        Architecture = 'arm64'
        Config       = [ordered]@{
            User         = '1654'
            Env          = $Environment
            ExposedPorts = [ordered]@{ '8443/tcp' = @{} }
            Labels       = [ordered]@{
                'org.opencontainers.image.title'    = $Title
                'org.opencontainers.image.licenses' = 'Apache-2.0'
                'org.opencontainers.image.version'  = '0.1.0'
            }
        }
    }
    Set-Content -LiteralPath (Join-Path $fixtureRoot 'exit.txt') -Value 0
    Set-Content -LiteralPath (Join-Path $fixtureRoot 'inspect.json') -Value (ConvertTo-Json -InputObject @($image) -Depth 5)
}

function Invoke-Check([string]$HostName, [string]$Title) {
    $script = Join-Path $repositoryRoot 'hosts' $HostName 'Dockerfile.test.ps1'
    $output = & pwsh -NoProfile -File $script -Image "${Title}:ci" -Platform linux/arm64 -Docker $standIn 2>&1 | Out-String
    return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = Get-ComparableText $output }
}

function Pass([string]$Name) {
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

    foreach ($hostName in $hosts.Keys) {
        $title = $hosts[$hostName].Title
        $environment = [string[]]$hosts[$hostName].Environment

        $dockerfile = Get-Content -LiteralPath (Join-Path $repositoryRoot 'hosts' $hostName 'Dockerfile') -Raw
        $required = @($environment) + @(
            'EXPOSE 8443'
            "org.opencontainers.image.title=`"$title`""
            'org.opencontainers.image.licenses="Apache-2.0"'
        )
        foreach ($entry in $required) {
            if (-not $dockerfile.Contains($entry, [StringComparison]::Ordinal)) {
                throw "The Dockerfile of $hostName doesn't set '$entry', which its check requires."
            }
        }
        Pass "$hostName sets what its check requires"

        Set-Inspect $title (@('PATH=/usr/bin') + $environment)
        $run = Invoke-Check $hostName $title
        if ($run.ExitCode -ne 0) {
            throw "The check of $hostName failed a conforming image with exit code $($run.ExitCode): $($run.Output)"
        }
        if (-not $run.Output.Contains("${title}:ci on linux/arm64 keeps the", [StringComparison]::Ordinal)) {
            throw "The check of $hostName printed '$($run.Output)' for a conforming image."
        }
        $arguments = (Get-Content -LiteralPath (Join-Path $fixtureRoot 'arguments.txt') -Raw).Trim()
        if ($arguments -cne "image inspect ${title}:ci") {
            throw "The check of $hostName gave the stand-in '$arguments', not 'image inspect ${title}:ci'."
        }
        Pass "$hostName's check passes a conforming image"

        Set-Inspect $title (@('PATH=/usr/bin') + @($environment | Select-Object -Skip 1))
        $run = Invoke-Check $hostName $title
        if ($run.ExitCode -eq 0) {
            throw "The check of $hostName passed an image without '$($environment[0])'."
        }
        if (-not $run.Output.Contains("doesn't set $($environment[0])", [StringComparison]::Ordinal)) {
            throw "The check of $hostName printed '$($run.Output)', not a problem naming '$($environment[0])'."
        }
        Pass "$hostName's check fails an image without its first setting"
    }

    Write-Host "$testCount dockerfile-checks checks passed."
}
finally {
    if (Test-Path -LiteralPath $fixtureRoot) {
        Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
    }
}
