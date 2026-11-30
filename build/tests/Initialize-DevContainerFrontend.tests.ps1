#!/usr/bin/env pwsh
#requires -version 7.4

<#
.SYNOPSIS
    Checks build/Initialize-DevContainerFrontend.ps1 against a fixture Node.js distribution that a local listener serves.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script = Join-Path (Split-Path -Parent $PSScriptRoot) 'Initialize-DevContainerFrontend.ps1'
$pwshPath = (Get-Process -Id $PID).Path
$testCount = 0

function Pass([string]$Name) {
    $script:testCount++
    Write-Host "PASS: $Name"
}

function Assert-True([bool]$Condition, [string]$Name, [string]$Detail) {
    if (-not $Condition) {
        throw "Test '$Name' failed: $Detail"
    }
}

# A child's error message wraps at its console's width and continues after a '|' gutter, so the text is compared with
# the gutters removed and each whitespace run collapsed to one space.
function Get-ComparableText([string]$Text) {
    $plain = $Text -replace '\x1b\[[0-9;?]*[A-Za-z]', ''
    $joined = $plain -replace '(?m)^[ \t]*\|[ \t]?', ''
    return $joined -replace '\s+', ' '
}

if (-not $IsLinux) {
    $output = & $pwshPath -NoProfile -File $script 2>&1 | Out-String
    $exitCode = $LASTEXITCODE
    $text = Get-ComparableText $output
    $name = 'the script refuses a system that isn''t Linux'
    Assert-True ($exitCode -ne 0 -and $text.Contains('installs Node.js for the Linux dev container', [StringComparison]::Ordinal)) $name "exit code $exitCode, output: $text"
    Pass $name
    Write-Host "Initialize dev container frontend: $testCount tests passed."
    return
}

$fixtureRoot = Join-Path ([IO.Path]::GetTempPath()) "identity-devcontainer-frontend-$([guid]::NewGuid().ToString('N'))"
$repoRoot = Join-Path $fixtureRoot 'repo'
$distRoot = Join-Path $fixtureRoot 'dist'
$stageRoot = Join-Path $fixtureRoot 'stage'
$tmpRoot = Join-Path $fixtureRoot 'tmp'
$marker = Join-Path $fixtureRoot 'frontend-install.ran'
$nodeVersionPath = Join-Path $repoRoot 'frontend/.node-version'
$arch = switch ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture) {
    'X64' { 'x64' }
    'Arm64' { 'arm64' }
    default { throw "Node.js has no Linux archive for $_." }
}
$envNames = 'HOME', 'TMPDIR', 'PATH', 'FAKE_FRONTEND_EXIT', 'DOTNET_EnableDiagnostics'
$savedEnv = @{}
foreach ($envName in $envNames) { $savedEnv[$envName] = [Environment]::GetEnvironmentVariable($envName) }
$listener = $null
$job = $null

function Write-Text([string]$Path, [string]$Text) {
    $null = New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Path)
    Set-Content -LiteralPath $Path -Value $Text -NoNewline
}

# Builds the release's archive, whose bin/node is a shell script that prints the release's version, and its valid
# SHASUMS256.txt, in the served distribution.
function New-Release([string]$Version) {
    $name = "node-$Version-linux-$arch"
    $folder = Join-Path $stageRoot $name
    Write-Text (Join-Path $folder 'bin/node') "#!/bin/sh`necho $Version`n"
    chmod +x (Join-Path $folder 'bin/node')
    $releaseRoot = Join-Path $distRoot $Version
    $null = New-Item -ItemType Directory -Force -Path $releaseRoot
    tar -czf (Join-Path $releaseRoot "$name.tar.gz") -C $stageRoot $name
    if ($LASTEXITCODE) { throw "tar -czf failed with exit code $LASTEXITCODE." }
    Write-Sums $Version 'valid'
}

# Writes the release's SHASUMS256.txt: valid has the archive's SHA-256, wrong has another hash and missing has a line
# for another file only.
function Write-Sums([string]$Version, [ValidateSet('valid', 'wrong', 'missing')][string]$Kind) {
    $name = "node-$Version-linux-$arch.tar.gz"
    $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $distRoot $Version $name)).Hash.ToLowerInvariant()
    $other = "node-$Version-win-x64.zip"
    $otherLine = "$('0' * 64)  $other`n"
    $text = switch ($Kind) {
        'valid' { "$hash  $name`n$otherLine" }
        'wrong' { "$('f' * 64)  $name`n$otherLine" }
        'missing' { $otherLine }
    }
    Write-Text (Join-Path $distRoot $Version 'SHASUMS256.txt') $text
}

function Get-FreePort {
    $probe = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $probe.Start()
    try { return $probe.LocalEndpoint.Port } finally { $probe.Stop() }
}

# Runs the script in a child with its own HOME and the fixture's temp folder, and a PATH that holds no node.
function Invoke-Setup([string]$HomePath, [int]$FrontendExit = 0) {
    $null = New-Item -ItemType Directory -Force -Path $HomePath
    $nodeFree = @($savedEnv['PATH'] -split [IO.Path]::PathSeparator | Where-Object {
            $_ -and -not (Test-Path -LiteralPath (Join-Path $_ 'node') -PathType Leaf)
        })
    $env:HOME = $HomePath
    $env:TMPDIR = $tmpRoot
    $env:PATH = $nodeFree -join [IO.Path]::PathSeparator
    $env:FAKE_FRONTEND_EXIT = "$FrontendExit"
    $env:DOTNET_EnableDiagnostics = '0'
    $childScript = Join-Path $repoRoot 'build/Initialize-DevContainerFrontend.ps1'
    $output = & $pwshPath -NoProfile -File $childScript -DistUrl "http://127.0.0.1:$port" 2>&1 | Out-String
    return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = Get-ComparableText $output }
}

function Assert-Run([string]$Name, [object]$Run, [bool]$Succeeds, [string]$Fragment) {
    $ok = if ($Succeeds) { $Run.ExitCode -eq 0 } else { $Run.ExitCode -ne 0 }
    $found = $Run.Output.Contains($Fragment, [StringComparison]::Ordinal)
    $expectsFragment = $Fragment.Length -gt 0
    Assert-True ($ok -and (-not $expectsFragment -or $found)) $Name "exit code $($Run.ExitCode), expected '$Fragment' in: $($Run.Output)"
}

function Assert-TempEmpty([string]$Name) {
    $left = @(Get-ChildItem -LiteralPath $tmpRoot -Force | ForEach-Object Name)
    Assert-True ($left.Count -eq 0) $Name "the temp folder holds $($left -join ', ')"
}

function Get-Resolved([string]$Path) {
    return (Get-Item -LiteralPath $Path).ResolveLinkTarget($true).FullName
}

try {
    $null = New-Item -ItemType Directory -Force -Path $tmpRoot
    $buildFolder = Join-Path $repoRoot 'build'
    $null = New-Item -ItemType Directory -Force -Path $buildFolder
    Copy-Item -LiteralPath $script -Destination $buildFolder
    Write-Text (Join-Path $buildFolder 'frontend-install.ps1') @"
Set-Content -LiteralPath '$marker' -Value 'ran'
exit ([int] ('0' + `$env:FAKE_FRONTEND_EXIT))
"@
    Write-Text $nodeVersionPath '99'

    foreach ($version in 'v99.1.0', 'v98.0.5') { New-Release $version }
    Write-Text (Join-Path $distRoot 'index.json') (ConvertTo-Json -InputObject @(
            @{ version = 'v100.0.0' }, @{ version = 'v99.1.0' }, @{ version = 'v99.0.0' }, @{ version = 'v98.0.5' }))

    $port = Get-FreePort
    $listener = [Net.HttpListener]::new()
    $listener.Prefixes.Add("http://127.0.0.1:$port/")
    $listener.Start()
    $job = Start-ThreadJob -ArgumentList $listener, $distRoot -ScriptBlock {
        param($Listener, $Root)
        while ($Listener.IsListening) {
            try { $context = $Listener.GetContext() } catch { break }
            try {
                $file = Join-Path $Root $context.Request.Url.AbsolutePath.TrimStart('/')
                if (Test-Path -LiteralPath $file -PathType Leaf) {
                    $bytes = [IO.File]::ReadAllBytes($file)
                    $context.Response.ContentLength64 = $bytes.Length
                    $context.Response.OutputStream.Write($bytes, 0, $bytes.Length)
                }
                else {
                    $context.Response.StatusCode = 404
                }
            }
            finally { $context.Response.Close() }
        }
    }

    $home1 = Join-Path $fixtureRoot 'home1'
    $nodeDir = Join-Path $home1 '.node'

    $run = Invoke-Setup $home1
    Assert-Run 'installs' $run $true 'Installed Node.js v99.1.0'
    Assert-True (Test-Path -LiteralPath (Join-Path $nodeDir 'v99.1.0/bin/node') -PathType Leaf) 'installs' 'the node binary is missing'
    Assert-True ((Get-Resolved (Join-Path $nodeDir 'current')) -eq (Join-Path $nodeDir 'v99.1.0')) 'installs' 'current does not link to v99.1.0'
    Assert-True (Test-Path -LiteralPath $marker) 'installs' 'frontend-install.ps1 did not run'
    Assert-TempEmpty 'installs'
    Pass 'the script installs the newest release of the pinned major'

    $run = Invoke-Setup $home1
    Assert-Run 'keeps' $run $true ''
    Assert-True (-not $run.Output.Contains('Installed Node.js', [StringComparison]::Ordinal)) 'keeps' "the second run installed again: $($run.Output)"
    Pass 'the script keeps a Node.js of the pinned major'

    Write-Text $nodeVersionPath '98'
    $run = Invoke-Setup $home1
    Assert-Run 'replaces the link' $run $true 'Installed Node.js v98.0.5'
    Assert-True ((Get-Resolved (Join-Path $nodeDir 'current')) -eq (Join-Path $nodeDir 'v98.0.5')) 'replaces the link' 'current does not link to v98.0.5'
    Pass 'the script replaces the link when the pin moves'
    Write-Text $nodeVersionPath '99'

    Write-Sums 'v99.1.0' 'wrong'
    $home2 = Join-Path $fixtureRoot 'home2'
    $run = Invoke-Setup $home2
    Assert-Run 'wrong hash' $run $false 'doesn''t match the SHA-256'
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $home2 '.node'))) 'wrong hash' 'a version folder was installed'
    Assert-TempEmpty 'wrong hash'
    Pass 'the script refuses an archive whose hash is wrong'

    Write-Sums 'v99.1.0' 'missing'
    $run = Invoke-Setup (Join-Path $fixtureRoot 'home3')
    Assert-Run 'missing line' $run $false 'has no line for'
    Assert-TempEmpty 'missing line'
    Pass 'the script refuses an archive that SHASUMS256.txt omits'

    Write-Sums 'v99.1.0' 'valid'
    $run = Invoke-Setup (Join-Path $fixtureRoot 'home4') 7
    Assert-True ($run.ExitCode -eq 7) 'frontend-install exit code' "expected exit code 7, got $($run.ExitCode): $($run.Output)"
    Pass 'the script exits with the exit code of frontend-install.ps1'
}
finally {
    foreach ($envName in $envNames) { [Environment]::SetEnvironmentVariable($envName, $savedEnv[$envName]) }
    if ($listener) { $listener.Close() }
    if ($job) {
        Stop-Job -Job $job
        Remove-Job -Job $job -Force
    }
    if (Test-Path -LiteralPath $fixtureRoot) {
        Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
    }
}

Write-Host "Initialize dev container frontend: $testCount tests passed."
