#requires -version 7

<#
.SYNOPSIS
    Functions the build scripts share; a script dot-sources it after setting strict mode: . (Join-Path $PSScriptRoot 'script-helpers.ps1').
.DESCRIPTION
    Get-RelativePath returns the path from a base folder to a path with `/` separators. Get-Field returns a property of
    an object that ConvertFrom-Json made, matching the name case-sensitively, and $null when the value is not such an
    object or has no such property. The file sets no strict mode and declares no parameters: the caller's apply.
#>

# The path from $Base to $Path with `/` separators, as a problem or report names a file.
function Get-RelativePath([string]$Base, [string]$Path) {
    return [IO.Path]::GetRelativePath($Base, $Path).Replace('\', '/')
}

# Reads a property of an object ConvertFrom-Json made, whose keys are case-sensitive as JSON's are; a list value comes
# back unrolled, so a caller that needs an array wraps the call in @().
function Get-Field([object]$Value, [string]$Name) {
    if ($null -eq $Value -or $Value -isnot [System.Management.Automation.PSCustomObject]) {
        return $null
    }
    $property = $Value.PSObject.Properties[$Name]
    if ($null -eq $property -or $property.Name -cne $Name) {
        return $null
    }
    return $property.Value
}
