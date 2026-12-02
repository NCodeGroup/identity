#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Stamps a release's version into an OpenAPI document's info.version.
.DESCRIPTION
    Each release's publish-charts-and-openapi.yml stamps the release's version into the document build/openapi.ps1
    generates (ADR-1505). A version with a character outside [0-9A-Za-z.-] is refused before the document is read. The
    document is rewritten indented, UTF-8 without a byte order mark, with LF line endings.
.PARAMETER Document
    The OpenAPI document to stamp, such as artifacts/openapi/v1.json.
.PARAMETER Version
    The version to stamp into info.version, such as 0.1.0.
.EXAMPLE
    ./build/openapi-version.ps1 -Document artifacts/openapi/v1.json -Version 0.1.0
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Document,
    [Parameter(Mandatory)][string]$Version
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ($Version -cnotmatch '^[0-9A-Za-z.-]+\z') { throw "The version '$Version' is not a version such as 0.1.0." }

try {
    $node = [System.Text.Json.Nodes.JsonNode]::Parse((Get-Content -LiteralPath $Document -Raw))
}
catch {
    throw "${Document}: can't be read as JSON: $($_.Exception.Message)"
}

$info = $null
if ($node -is [System.Text.Json.Nodes.JsonObject]) { $info = $node['info'] }
if ($info -isnot [System.Text.Json.Nodes.JsonObject]) { throw "${Document}: has no info object." }

$info['version'] = $Version

$options = [System.Text.Json.JsonSerializerOptions]::new()
$options.WriteIndented = $true
$text = $node.ToJsonString($options).ReplaceLineEndings("`n")
Set-Content -LiteralPath $Document -Value $text -NoNewline -Encoding utf8NoBOM
