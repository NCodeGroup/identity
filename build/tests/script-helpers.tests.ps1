#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks the functions in build/script-helpers.ps1.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot '..' 'script-helpers.ps1')

$testCount = 0

function Assert-Equal([string]$Name, [object]$Actual, [object]$Expected) {
    if ($Actual -cne $Expected -or ($null -eq $Actual) -ne ($null -eq $Expected)) {
        throw "Test '$Name' expected '$Expected', got '$Actual'."
    }
    $script:testCount++
    Write-Host "PASS: $Name"
}

$parent = Join-Path ([System.IO.Path]::GetTempPath()) "identity-script-helpers-$([guid]::NewGuid().ToString('N'))"
$base = Join-Path $parent 'base'

Assert-Equal 'a path below the base is relative to it' (Get-RelativePath $base (Join-Path $base 'a' 'b')) 'a/b'
Assert-Equal 'a path beside the base climbs out of it' (Get-RelativePath $base (Join-Path $parent 'other' 'c')) '../other/c'

$o = '{"a":1,"n":null,"list":[1,2],"inner":{"b":"x"}}' | ConvertFrom-Json

Assert-Equal 'a property is read' (Get-Field $o 'a') 1
Assert-Equal 'a property name is case-sensitive' (Get-Field $o 'A') $null
Assert-Equal 'a missing property is null' (Get-Field $o 'missing') $null
Assert-Equal 'a null property is null' (Get-Field $o 'n') $null
Assert-Equal 'a list property wrapped in @() is an array' @(Get-Field $o 'list').Count 2
Assert-Equal 'a nested object is read' (Get-Field (Get-Field $o 'inner') 'b') 'x'
Assert-Equal 'a null value has no property' (Get-Field $null 'a') $null
Assert-Equal 'a string has no property' (Get-Field 'text' 'Length') $null
Assert-Equal 'a hashtable has no property' (Get-Field @{ a = 1 } 'a') $null

Write-Host "$testCount script-helpers checks passed."
