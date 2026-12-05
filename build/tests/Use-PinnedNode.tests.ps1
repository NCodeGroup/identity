#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks build/Use-PinnedNode.ps1 against fixture nvs homes, stub node commands and a stub .template/Use-Node.ps1.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script = Join-Path $PSScriptRoot '..' 'Use-PinnedNode.ps1'
$fixtureRoot = Join-Path ([System.IO.Path]::GetTempPath()) "identity-use-pinned-node-$([guid]::NewGuid().ToString('N'))"
$pwshPath = [System.Environment]::ProcessPath
$testCount = 0

# Collapses a child's output to one line: a wrapped error message loses its `|` gutters, and each whitespace run becomes
# one space.
function Get-ComparableText([string]$Text) {
    $plain = $Text -replace '\x1b\[[0-9;?]*[A-Za-z]', ''
    $joined = $plain -replace '(?m)^[ \t]*\|[ \t]?', ''
    return $joined -replace '\s+', ' '
}

# Writes a stub node, a node.ps1 that prints the given version, into a folder and returns the folder.
function New-StubNode([string]$Folder, [string]$Version) {
    $null = [System.IO.Directory]::CreateDirectory($Folder)
    $stub = Join-Path $Folder 'node.ps1'
    Set-Content -LiteralPath $stub -Value "'$Version'"
    if (-not $IsWindows) {
        & chmod +x $stub
    }
    return $Folder
}

# Builds a repository folder that holds a .node-version and a stub .template/Use-Node.ps1, whose body the caller gives,
# and returns the repository folder.
function New-Repository([string]$Name, [string]$UseNodeBody) {
    $root = Join-Path $fixtureRoot $Name 'repo'
    $null = [System.IO.Directory]::CreateDirectory((Join-Path $root '.template'))
    Set-Content -LiteralPath (Join-Path $root '.node-version') -Value '22'
    Set-Content -LiteralPath (Join-Path $root '.template' 'Use-Node.ps1') -Value $UseNodeBody
    return $root
}

# Builds a stub Use-Node.ps1 body that prepends a folder holding a stub node of the given version to PATH, and creates
# that folder under the named fixture. Returns the body and the folder.
function New-SelectingUseNode([string]$Name, [string]$Version) {
    $folder = New-StubNode (Join-Path $fixtureRoot $Name 'selected') $Version
    $body = "`$env:PATH = '$folder' + [IO.Path]::PathSeparator + `$env:PATH"
    return @{ Body = $body; Folder = $folder }
}

# Runs the script in a child pwsh whose PATH holds only its own pwsh's folder, so no node of this machine is found, and
# returns the exit code, the output, the node version the script left and the first folder of PATH afterwards.
function Invoke-PinnedNode([string]$Root, [string]$NvsHome, [string]$BinarySubdirectory) {
    $scriptPath = (Resolve-Path -LiteralPath $script).Path
    $pwshFolder = Split-Path -Parent $pwshPath
    $command = @(
        "`$ErrorActionPreference = 'Stop'"
        "Set-StrictMode -Version Latest"
        "`$env:PATH = '$pwshFolder'"
        ". '$scriptPath' -RepositoryRoot '$Root' -NvsHome '$NvsHome' -BinarySubdirectory '$BinarySubdirectory'"
        "Write-Output ""NODE=`$nodeVersion"""
        "Write-Output ""FIRST=`$((`$env:PATH -split [IO.Path]::PathSeparator)[0])"""
    ) -join '; '
    $output = (& $pwshPath -NoProfile -Command $command 2>&1 | Out-String)
    $exitCode = $LASTEXITCODE
    $node = if ($output -cmatch '(?m)^NODE=(?<value>.*?)\r?$') { $Matches.value }
    $first = if ($output -cmatch '(?m)^FIRST=(?<value>.*?)\r?$') { $Matches.value }
    return @{ ExitCode = $exitCode; Output = $output; Node = $node; First = $first }
}

function Assert-Equal([string]$Name, [string]$Expected, [string]$Actual) {
    if (-not [string]::Equals($Expected, $Actual, [StringComparison]::Ordinal)) {
        throw "Test '$Name' expected '$Expected', got '$Actual'."
    }
}

function Assert-Success([string]$Name, [hashtable]$Run, [string]$ExpectedNode, [string]$ExpectedFirst) {
    if ($Run.ExitCode -ne 0) {
        throw "Test '$Name' expected exit code 0, got $($Run.ExitCode): $($Run.Output)"
    }
    Assert-Equal "$Name (node version)" $ExpectedNode $Run.Node
    Assert-Equal "$Name (first folder of PATH)" $ExpectedFirst $Run.First
    $script:testCount++
    Write-Host "PASS: $Name"
}

# Builds an NVS install, a stub node under <home>/node/<version>/<binary subdirectory>, and returns its folder.
function New-NvsInstall([string]$NvsHome, [string]$Version, [string]$BinarySubdirectory) {
    $folder = Join-Path $NvsHome 'node' $Version $BinarySubdirectory
    return New-StubNode $folder "v$Version"
}

$doNothing = '# Selects nothing.'

try {
    $nvsHome = Join-Path $fixtureRoot 'newest' 'nvs'
    $null = New-NvsInstall $nvsHome '22.9.0' 'x64'
    $expected = New-NvsInstall $nvsHome '22.22.2' 'x64'
    $root = New-Repository 'newest' $doNothing
    $run = Invoke-PinnedNode $root $nvsHome 'x64'
    Assert-Success 'the newest install of the major is put first on PATH' $run 'v22.22.2' $expected

    $nvsHome = Join-Path $fixtureRoot 'arm64' 'nvs'
    $null = New-NvsInstall $nvsHome '22.30.0' 'x64'
    $expected = New-NvsInstall $nvsHome '22.22.2' (Join-Path 'arm64' 'bin')
    $root = New-Repository 'arm64' $doNothing
    $run = Invoke-PinnedNode $root $nvsHome (Join-Path 'arm64' 'bin')
    Assert-Success 'the binary subdirectory names the folder put first on PATH' $run 'v22.22.2' $expected

    $nvsHome = Join-Path $fixtureRoot 'other-major' 'nvs'
    $null = New-NvsInstall $nvsHome '24.1.0' 'x64'
    $selecting = New-SelectingUseNode 'other-major' 'v22.22.2'
    $root = New-Repository 'other-major' $selecting.Body
    $run = Invoke-PinnedNode $root $nvsHome 'x64'
    Assert-Success 'an install of another major is ignored' $run 'v22.22.2' $selecting.Folder

    $nvsHome = Join-Path $fixtureRoot 'no-install' 'nvs'
    $selecting = New-SelectingUseNode 'no-install' 'v22.22.2'
    $root = New-Repository 'no-install' $selecting.Body
    $run = Invoke-PinnedNode $root $nvsHome 'x64'
    Assert-Success 'with no install, the template selector puts node on PATH' $run 'v22.22.2' $selecting.Folder

    $nvsHome = Join-Path $fixtureRoot 'not-found' 'nvs'
    $root = New-Repository 'not-found' $doNothing
    $run = Invoke-PinnedNode $root $nvsHome 'x64'
    if ($run.ExitCode -eq 0) {
        throw "Test 'a selector that finds no node fails' expected a failure, got: $($run.Output)"
    }
    $message = "Node.js 22 (pinned in .node-version) was not found; 'node' is not on PATH. Run " +
        './.template/Initialize-Nvs.ps1, which sets up nvs and installs that release, then re-run this script.'
    $output = Get-ComparableText $run.Output
    if (-not $output.Contains($message, [StringComparison]::Ordinal)) {
        throw "Test 'a selector that finds no node fails' expected the message '$message', got: $output"
    }
    $testCount++
    Write-Host "PASS: a selector that finds no node fails with the message that names Initialize-Nvs.ps1"

    Write-Host "$testCount Use-PinnedNode checks passed."
}
finally {
    if (Test-Path -LiteralPath $fixtureRoot) {
        Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
    }
}
