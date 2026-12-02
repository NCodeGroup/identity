#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks build/package-version.ps1 against fixture packages.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.IO.Compression.FileSystem

$script = Join-Path $PSScriptRoot '..' 'package-version.ps1'
$root = Join-Path ([IO.Path]::GetTempPath()) "package-version-tests-$([guid]::NewGuid().ToString('N'))"
$testCount = 0

# A wrapped error is joined onto one line.
function Get-ComparableText([string]$Text) {
    return ($Text -replace '\r?\n\s+\|\s?', ' ' -replace '\s+', ' ').Trim()
}

function New-Package([string]$Folder, [string]$Id, [string]$Version) {
    $path = Join-Path $Folder "$Id.$Version.nupkg"
    $archive = [IO.Compression.ZipFile]::Open($path, [IO.Compression.ZipArchiveMode]::Create)
    try {
        $entry = $archive.CreateEntry("$Id.nuspec")
        $writer = [IO.StreamWriter]::new($entry.Open())
        try {
            $writer.Write("<?xml version=`"1.0`"?><package xmlns=`"http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd`"><metadata><id>$Id</id><version>$Version</version></metadata></package>")
        }
        finally {
            $writer.Dispose()
        }
    }
    finally {
        $archive.Dispose()
    }
}

# A child process, so the script's strict mode, return and throw stay in it.
function Invoke-PackageVersion([string]$Folder, [string]$Tag) {
    $output = & pwsh -NoProfile -File $script -PackagesPath $Folder -Tag $Tag 2>&1 | Out-String
    return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = $output }
}

function Pass([string]$Name) {
    $script:testCount++
    Write-Host "PASS: $Name"
}

function Assert-Throws([string]$Name, [string]$Folder, [string]$Tag, [string]$Fragment) {
    $run = Invoke-PackageVersion $Folder $Tag
    $text = Get-ComparableText $run.Output
    if ($run.ExitCode -eq 0 -or -not $text.Contains($Fragment, [StringComparison]::Ordinal)) {
        throw "Test '$Name' expected an error containing '$Fragment', got exit code $($run.ExitCode): $text"
    }
    Pass $Name
}

try {
    $same = Join-Path $root 'same'
    $mixed = Join-Path $root 'mixed'
    $empty = Join-Path $root 'empty'
    foreach ($folder in @($same, $mixed, $empty)) {
        New-Item -ItemType Directory -Path $folder -Force | Out-Null
    }

    New-Package $same 'NCode.A' '0.1.0'
    New-Package $same 'NCode.B' '0.1.0'
    New-Package $mixed 'NCode.A' '0.1.0'
    New-Package $mixed 'NCode.B' '0.2.0'

    $run = Invoke-PackageVersion $same 'v0.1.0'
    $last = @($run.Output -split '\r?\n' | Where-Object { $_.Trim() })[-1].Trim()
    if ($run.ExitCode -ne 0 -or $last -ne '0.1.0') {
        throw "Test 'the tag names the packed version' expected exit 0 and 0.1.0, got $($run.ExitCode): $($run.Output)"
    }
    Pass 'the tag names the packed version'

    Assert-Throws 'another tag is refused' $same 'v0.2.0' 'The tag v0.2.0 does not name the packed version 0.1.0'
    Assert-Throws 'mixed versions are refused' $mixed 'v0.1.0' 'more than one version'
    Assert-Throws 'an empty folder is refused' $empty 'v0.1.0' 'No packages in'
}
finally {
    if (Test-Path -LiteralPath $root) {
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}

Write-Host "$testCount package-version checks passed."
