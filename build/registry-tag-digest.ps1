#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Prints the digest a registry holds under a repository's tag, or nothing when it holds none.

.DESCRIPTION
    publish-charts-and-openapi.yml pushes a chart or the OpenAPI document only when GHCR holds no manifest under the
    release's version, so a version is never pushed twice (ADR-1505). The token it asks for is the pull and push token
    of the job that publishes, so a package that doesn't exist yet answers 404 and not a refusal.

    Outputs one of three outcomes:
    - the digest, such as sha256:<64 hex digits>, when the registry holds a manifest under the tag;
    - nothing, when the registry answers 404 because it holds no manifest under the tag;
    - an error, when the token request or the manifest request gets another status, when the token answer has no
      token, or when the digest isn't a sha256 digest, so whether the tag is published can't be told.

.PARAMETER Repository
    The repository name, such as ncodegroup/charts/ncode-identity-host.

.PARAMETER Tag
    The tag to look up, such as 0.1.0.

.PARAMETER Username
    The user name that the token request signs in with.

.PARAMETER Token
    The password or access token that the token request signs in with.

.PARAMETER Registry
    The registry's address. Defaults to https://ghcr.io; a test serves a stand-in registry from a local listener.

.EXAMPLE
    ./build/registry-tag-digest.ps1 -Repository ncodegroup/charts/ncode-identity-host -Tag 0.1.0 -Username <user> -Token <token>
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Repository,
    [Parameter(Mandatory)][string]$Tag,
    [Parameter(Mandatory)][string]$Username,
    [Parameter(Mandatory)][string]$Token,
    [string]$Registry = 'https://ghcr.io'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

if ($Repository -cnotmatch '^[a-z0-9]+((\.|_|__|-+)[a-z0-9]+)*(/[a-z0-9]+((\.|_|__|-+)[a-z0-9]+)*)*\z') {
    throw "'$Repository' isn't a repository name such as ncodegroup/charts/ncode-identity-host."
}
if ($Tag -cnotmatch '^[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}\z') {
    throw "'$Tag' isn't a tag such as 0.1.0."
}
$uri = $null
if (-not [Uri]::TryCreate($Registry, [UriKind]::Absolute, [ref]$uri) -or $uri.Scheme -notin 'http', 'https') {
    throw "$Registry isn't an http or https address."
}
$authority = $uri.Authority
$root = $Registry.TrimEnd('/')

$basic = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("${Username}:${Token}"))
$tokenResponse = Invoke-WebRequest -Uri "$root/token?service=$authority&scope=repository:${Repository}:pull,push" `
    -Headers @{ Authorization = "Basic $basic" } -SkipHttpErrorCheck -TimeoutSec 60
if ([int]$tokenResponse.StatusCode -ne 200) {
    throw "$authority answered $([int]$tokenResponse.StatusCode) to the token request for $Repository, so whether ${Repository}:${Tag} is published can't be told."
}
$bearer = $null
try {
    $body = $tokenResponse.Content | ConvertFrom-Json -ErrorAction Stop
    $property = if ($null -ne $body) { $body.PSObject.Properties['token'] } else { $null }
    if ($property) { $bearer = $property.Value }
}
catch { $bearer = $null }
if ($bearer -isnot [string] -or [string]::IsNullOrEmpty($bearer)) {
    throw "$authority gave no token for $Repository, so whether ${Repository}:${Tag} is published can't be told."
}

$accept = 'application/vnd.oci.image.manifest.v1+json, application/vnd.oci.image.index.v1+json'
$response = Invoke-WebRequest -Method Head -Uri "$root/v2/$Repository/manifests/$Tag" `
    -Headers @{ Authorization = "Bearer $bearer"; Accept = $accept } -SkipHttpErrorCheck -TimeoutSec 60
$status = [int]$response.StatusCode
if ($status -eq 404) {
    return
}
if ($status -ne 200) {
    throw "$authority answered $status for ${Repository}:${Tag}, so whether it is published can't be told."
}
$digest = "$($response.Headers['Docker-Content-Digest'])"
if ($digest -cnotmatch '^sha256:[0-9a-f]{64}\z') {
    throw "$authority gave ${Repository}:${Tag} the digest '$digest', not a sha256 digest."
}
$digest
