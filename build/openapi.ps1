#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Generates the reference host's OpenAPI document at build time and writes it to artifacts/openapi/v1.json.
.DESCRIPTION
    The script builds the reference host (unless -NoBuild), then runs the GenerateOpenApiDocuments target of
    Microsoft.Extensions.ApiDescription.Server in the Staging environment with LocalDevelopment:Enabled, an ephemeral
    root key, a static issuer and a control-plane cell, so the host starts without a database or a secret store and maps
    every route. The document describes the product whatever the ApiReference switches say (ADR-1481). Each release's
    publish-charts-and-openapi.yml stamps the release's version into it with build/openapi-version.ps1 (ADR-1505). The
    script prints the document's path.
.PARAMETER Configuration
    The build configuration. Defaults to Release.
.PARAMETER NoBuild
    Skips the build of the host and generates from its existing output.
.EXAMPLE
    ./build/openapi.ps1
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [switch]$NoBuild
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$hostDirectory = Join-Path $repositoryRoot 'hosts' 'NCode.Identity.OpenId.Host'
$hostProject = Join-Path $hostDirectory 'NCode.Identity.OpenId.Host.csproj'
$documentPath = Join-Path $repositoryRoot 'artifacts' 'openapi' 'v1.json'

if (-not $NoBuild) {
    # -m:2 caps the build at two parallel nodes, so it shares the machine with other builds (repository.instructions.md).
    & dotnet build $hostProject -c $Configuration -m:2 --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed with exit code $LASTEXITCODE." }
}

$environment = [ordered]@{
    'ASPNETCORE_ENVIRONMENT'                         = 'Staging'
    # A placeholder that only satisfies the host's startup validation; the document names no server, so it never
    # carries this issuer.
    'OpenId__TenantResolution__StaticSingle__Issuer' = 'https://identity.example'
    # The host's base configuration names no cell. A control-plane cell maps every route, so the document describes the
    # platform and team routes too.
    'Cell__Name'                                     = 'openapi'
    'Cell__Region'                                   = 'openapi'
    'Cell__IsControlPlane'                           = 'true'
    'SecretProtection__RootKeyProvider'              = 'ephemeral'
    'LocalDevelopment__Enabled'                      = 'true'
}
$saved = @{}
foreach ($name in $environment.Keys) {
    $saved[$name] = [Environment]::GetEnvironmentVariable($name)
}

try {
    foreach ($name in $environment.Keys) {
        [Environment]::SetEnvironmentVariable($name, $environment[$name])
    }

    $cache = Join-Path $hostDirectory 'obj' 'NCode.Identity.OpenId.Host.OpenApiFiles.cache'
    if (Test-Path -LiteralPath $cache) { Remove-Item -LiteralPath $cache -Force }

    & dotnet msbuild $hostProject -t:GenerateOpenApiDocuments "-p:Configuration=$Configuration" -nologo
    if ($LASTEXITCODE -ne 0) { throw "GenerateOpenApiDocuments failed with exit code $LASTEXITCODE." }
}
finally {
    # A variable that was unset is removed, because PowerShell passes $null to a .NET string as '', which Linux keeps
    # as an empty value.
    foreach ($name in $environment.Keys) {
        if ($null -eq $saved[$name]) {
            Remove-Item -LiteralPath "Env:$name" -ErrorAction SilentlyContinue
        }
        else {
            [Environment]::SetEnvironmentVariable($name, $saved[$name])
        }
    }
}

if (-not (Test-Path -LiteralPath $documentPath)) { throw "${documentPath}: the OpenAPI document was not generated." }

Write-Host $documentPath
