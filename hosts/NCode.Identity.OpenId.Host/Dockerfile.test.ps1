#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks a built host image's contract: platform, non-root user, logging, HTTPS, bundles, port and labels.

.DESCRIPTION
    project-template's Container image check and publish-image.yml run this check against each image they build
    from the Dockerfile beside it, before they scan it (project-template ADR-0073). It runs build/image-contract.ps1
    with what the host image sets (ADR-1248, ADR-1504) and fails, naming each problem, when the image breaks it.

.PARAMETER Image
    The built image's tag, such as container-image:ci.

.PARAMETER Platform
    The platform the image was built for: linux/amd64 or linux/arm64.

.PARAMETER Docker
    The docker command that inspects the image; the fixture tests pass a stand-in.

.EXAMPLE
    ./hosts/NCode.Identity.OpenId.Host/Dockerfile.test.ps1 -Image ncode-identity-host:ci -Platform linux/amd64
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Image,
    [Parameter(Mandatory)][string]$Platform,
    [string]$Docker = 'docker'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$contract = Join-Path $PSScriptRoot '..' '..' 'build' 'image-contract.ps1'
$environment = @(
    'Logging__Console__FormatterName=json'
    'Logging__Console__FormatterOptions__UseUtcTimestamp=true'
    'Logging__Console__FormatterOptions__TimestampFormat=O'
    'ASPNETCORE_URLS=https://+:8443'
    'Kestrel__Certificates__Default__Path=/etc/ncode-identity/tls/tls.crt'
    'Kestrel__Certificates__Default__KeyPath=/etc/ncode-identity/tls/tls.key'
    'InteractiveAuthentication__BundleRootPath=/app/auth'
    'Setup__BundleRootPath=/app/setup'
)
$labels = @('org.opencontainers.image.title=ncode-identity-host', 'org.opencontainers.image.licenses=Apache-2.0')
$problems = @(& $contract -Image $Image -Platform $Platform -Docker $Docker -Environment $environment -Labels $labels)
if ($problems.Count) {
    throw "The host image breaks its contract (ADR-1248, ADR-1504): $($problems -join ' ')"
}
"$Image on $Platform keeps the host image's contract."
