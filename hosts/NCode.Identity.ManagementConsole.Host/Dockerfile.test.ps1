#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks a built management console image's contract: platform, non-root user, logging, HTTPS, bundles, port and labels.

.DESCRIPTION
    project-template's Container image check and publish-image.yml run this check against each image they build
    from the Dockerfile beside it, before they scan it (project-template ADR-0073). It runs build/image-contract.ps1,
    which requires what every host image keeps (build/image-contract.psd1), with the management console image's own
    bundle path and title label (ADR-1248, ADR-1504), and fails, naming each problem, when the image breaks it.

.PARAMETER Image
    The built image's tag, such as container-image:ci.

.PARAMETER Platform
    The platform the image was built for: linux/amd64 or linux/arm64.

.PARAMETER Docker
    The docker command that inspects the image; the fixture tests pass a stand-in.

.EXAMPLE
    ./hosts/NCode.Identity.ManagementConsole.Host/Dockerfile.test.ps1 -Image ncode-identity-management-console:ci -Platform linux/amd64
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
$environment = @('ManagementConsole__BundleRootPath=/app/mgmt')
$labels = @('org.opencontainers.image.title=ncode-identity-management-console')
$problems = @(& $contract -Image $Image -Platform $Platform -Docker $Docker -Environment $environment -Labels $labels)
if ($problems.Count) {
    throw "The management console image breaks its contract (ADR-1248, ADR-1504): $($problems -join ' ')"
}
"$Image on $Platform keeps the management console image's contract."
