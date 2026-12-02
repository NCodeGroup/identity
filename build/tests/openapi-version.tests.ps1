#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks that build/openapi-version.ps1 stamps a release's version into an OpenAPI document and refuses what it can't.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script = Join-Path $PSScriptRoot '..' 'openapi-version.ps1'
$testCount = 0

function Get-ComparableText([string]$Text) {
    $plain = $Text -replace '\x1b\[[0-9;?]*[A-Za-z]', ''
    $joined = $plain -replace '(?m)^[ \t]*\|[ \t]?', ''
    return $joined -replace '\s+', ' '
}

# A child process, so the script's strict mode and throw stay in it.
function Invoke-Stamp([string]$Document, [string]$Version) {
    $output = & pwsh -NoProfile -File $script -Document $Document -Version $Version 2>&1 | Out-String
    return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = (Get-ComparableText $output).Trim() }
}

function Pass([string]$Name) {
    $script:testCount++
    Write-Host "PASS: $Name"
}

function Assert-Throws([string]$Name, [string]$Document, [string]$Version, [string]$Fragment) {
    $run = Invoke-Stamp $Document $Version
    if ($run.ExitCode -eq 0 -or -not $run.Output.Contains((Get-ComparableText $Fragment), [StringComparison]::Ordinal)) {
        throw "Test '$Name' expected an error containing '$Fragment', got exit code $($run.ExitCode): $($run.Output)"
    }
    Pass $Name
}

$temp = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    $missing = Join-Path $temp 'missing.json'
    Assert-Throws 'a version with a space is refused before the document is read' $missing 'bad version' 'is not a version'
    Assert-Throws 'a shell character is refused' $missing '1.0;rm' 'is not a version'
    Assert-Throws 'a version ending in a line break is refused' $missing "0.1.0`n" 'is not a version'

    $valid = Join-Path $temp 'v1.json'
    Set-Content -LiteralPath $valid -NoNewline -Value '{"openapi":"3.1.1","info":{"title":"NCode Identity","version":"1.0.0"},"paths":{"/a":{}}}'
    $run = Invoke-Stamp $valid '0.1.0'
    if ($run.ExitCode -ne 0) { throw "Test 'a valid version is stamped' expected exit code 0, got $($run.ExitCode): $($run.Output)" }
    $text = Get-Content -LiteralPath $valid -Raw
    $json = $text | ConvertFrom-Json
    $bytes = Get-Content -LiteralPath $valid -AsByteStream -TotalCount 1
    if ($json.info.version -ne '0.1.0' -or $json.info.title -ne 'NCode Identity' -or $json.openapi -ne '3.1.1' -or
        $null -eq $json.paths.PSObject.Properties['/a'] -or $text.Contains("`r") -or $bytes[0] -eq 0xEF) {
        throw "Test 'a valid version is stamped' found an unexpected document: $text"
    }
    Pass 'a valid version is stamped into info.version and the document stays JSON'

    $notJson = Join-Path $temp 'not-json.json'
    Set-Content -LiteralPath $notJson -NoNewline -Value '{ "info": '
    Assert-Throws 'a document that is not JSON is refused' $notJson '0.1.0' "can't be read as JSON"

    $noInfo = Join-Path $temp 'no-info.json'
    $noInfoText = '{"openapi":"3.1.1"}'
    Set-Content -LiteralPath $noInfo -NoNewline -Value $noInfoText
    Assert-Throws 'a document without an info object is refused and left as it is' $noInfo '0.1.0' 'has no info object'
    if ((Get-Content -LiteralPath $noInfo -Raw) -cne $noInfoText) { throw 'Test: the refused document was changed.' }
}
finally {
    Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host "OpenAPI version: $testCount tests passed."
