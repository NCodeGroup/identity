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

# Sets an environment variable of this process, or removes it when the value is $null. Passing $null straight to
# SetEnvironmentVariable doesn't remove it: PowerShell converts it to the empty string for the [string] parameter, so
# [NullString]::Value is what it takes.
function Set-EnvironmentValue([string]$Name, [AllowNull()][object]$Value) {
    if ($null -eq $Value) {
        [System.Environment]::SetEnvironmentVariable($Name, [NullString]::Value)
    }
    else {
        [System.Environment]::SetEnvironmentVariable($Name, [string]$Value)
    }
}

# Runs the script in a child pwsh whose PATH holds only its own pwsh's folder, so no node of this machine is found, and
# returns the exit code, the output, the node version the script left and the first folder of PATH afterwards. The
# script's arguments are the given text. The child inherits this process's environment with the given variables set, a
# $null value removing the variable; each is restored here afterwards, because the child reads $HOME when it starts.
function Invoke-PinnedNodeChild([string]$ScriptArguments, [hashtable]$ChildEnvironment) {
    $scriptPath = (Resolve-Path -LiteralPath $script).Path
    $pwshFolder = Split-Path -Parent $pwshPath
    $command = @(
        "`$ErrorActionPreference = 'Stop'"
        "Set-StrictMode -Version Latest"
        "`$env:PATH = '$pwshFolder'"
        ". '$scriptPath' $ScriptArguments"
        "Write-Output ""NODE=`$nodeVersion"""
        "Write-Output ""FIRST=`$((`$env:PATH -split [IO.Path]::PathSeparator)[0])"""
    ) -join '; '
    $saved = @{}
    foreach ($name in $ChildEnvironment.Keys) {
        $saved[$name] = [System.Environment]::GetEnvironmentVariable($name)
    }
    try {
        foreach ($name in $ChildEnvironment.Keys) {
            Set-EnvironmentValue $name $ChildEnvironment[$name]
        }
        $output = (& $pwshPath -NoProfile -Command $command 2>&1 | Out-String)
        $exitCode = $LASTEXITCODE
    }
    finally {
        foreach ($name in $saved.Keys) {
            Set-EnvironmentValue $name $saved[$name]
        }
    }
    $node = if ($output -cmatch '(?m)^NODE=(?<value>.*?)\r?$') { $Matches.value }
    $first = if ($output -cmatch '(?m)^FIRST=(?<value>.*?)\r?$') { $Matches.value }
    return @{ ExitCode = $exitCode; Output = $output; Node = $node; First = $first }
}

# Runs the script with every argument given. The child sees no nvs home and a fixture HOME and LOCALAPPDATA, so nothing
# of this machine's nvs is found.
function Invoke-PinnedNode([string]$Root, [string]$NvsHome, [string]$BinarySubdirectory) {
    $isolatedHome = Join-Path $fixtureRoot 'isolated-home'
    $null = [System.IO.Directory]::CreateDirectory($isolatedHome)
    $childEnvironment = @{ NVS_HOME = $null; LOCALAPPDATA = $isolatedHome; HOME = $isolatedHome }
    $arguments = "-RepositoryRoot '$Root' -NvsHome '$NvsHome' -BinarySubdirectory '$BinarySubdirectory'"
    return Invoke-PinnedNodeChild $arguments $childEnvironment
}

# Runs the script with -RepositoryRoot alone, so it derives the nvs home and the binary subdirectory itself, in a child
# that inherits the given environment variables.
function Invoke-PinnedNodeWithDefaults([string]$Root, [hashtable]$ChildEnvironment) {
    $arguments = "-RepositoryRoot '$Root'"
    return Invoke-PinnedNodeChild $arguments $ChildEnvironment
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

    # The folder that holds node under an nvs version folder, as the script maps this machine's architecture.
    $hostArchitecture = switch ([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture) {
        X64 { 'x64' }
        Arm64 { 'arm64' }
        X86 { 'x86' }
        default { $null }
    }
    if ($hostArchitecture) {
        $hostFolder = if ($IsWindows) { $hostArchitecture } else { Join-Path $hostArchitecture 'bin' }

        $nvsHome = Join-Path $fixtureRoot 'env-home' 'custom-nvs'
        $null = New-NvsInstall $nvsHome '22.9.0' $hostFolder
        $expected = New-NvsInstall $nvsHome '22.22.2' $hostFolder
        $unusedHome = Join-Path $fixtureRoot 'env-home' 'unused'
        $null = [System.IO.Directory]::CreateDirectory($unusedHome)
        $root = New-Repository 'env-home' $doNothing
        $childEnvironment = @{ NVS_HOME = $nvsHome; LOCALAPPDATA = $unusedHome; HOME = $unusedHome }
        $run = Invoke-PinnedNodeWithDefaults $root $childEnvironment
        Assert-Success 'by default NVS_HOME names the nvs home and the architecture folder is derived' $run `
            'v22.22.2' $expected

        $userHome = Join-Path $fixtureRoot 'default-home' 'user'
        $defaultName = if ($IsWindows) { 'nvs' } else { '.nvs' }
        $nvsHome = Join-Path $userHome $defaultName
        $null = New-NvsInstall $nvsHome '22.9.0' $hostFolder
        $expected = New-NvsInstall $nvsHome '22.22.2' $hostFolder
        $root = New-Repository 'default-home' $doNothing
        $childEnvironment = @{ NVS_HOME = $null; LOCALAPPDATA = $userHome; HOME = $userHome }
        $run = Invoke-PinnedNodeWithDefaults $root $childEnvironment
        Assert-Success "by default, with no NVS_HOME, the platform's home holds the install found" $run `
            'v22.22.2' $expected
    }

    # Only the environment is checked, so the run may fail with the not-found message.
    $restoredNames = @('ZZ_PINNED_NODE_TEST_UNSET', 'NVS_HOME', 'HOME', 'LOCALAPPDATA')
    $before = @{}
    foreach ($name in $restoredNames) {
        $before[$name] = [System.Environment]::GetEnvironmentVariable($name)
    }
    $root = New-Repository 'restored' $doNothing
    $childEnvironment = @{ NVS_HOME = $null; HOME = $null; LOCALAPPDATA = $null; ZZ_PINNED_NODE_TEST_UNSET = 'x' }
    $null = Invoke-PinnedNodeWithDefaults $root $childEnvironment
    foreach ($name in $restoredNames) {
        $after = [System.Environment]::GetEnvironmentVariable($name)
        $expectedValue = $before[$name]
        if ($null -eq $expectedValue) {
            if ($null -ne $after) {
                throw "Test 'the environment of this process is restored after a child run, an unset variable " +
                    "staying unset' expected $name to stay unset, got '$after'."
            }
        }
        elseif (-not [string]::Equals($expectedValue, $after, [StringComparison]::Ordinal)) {
            throw "Test 'the environment of this process is restored after a child run, an unset variable " +
                "staying unset' expected $name to be '$expectedValue', got '$after'."
        }
    }
    $testCount++
    Write-Host 'PASS: the environment of this process is restored after a child run, an unset variable staying unset'

    Write-Host "$testCount Use-PinnedNode checks passed."
}
finally {
    if (Test-Path -LiteralPath $fixtureRoot) {
        Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
    }
}
