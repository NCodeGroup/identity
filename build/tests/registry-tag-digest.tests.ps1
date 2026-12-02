#!/usr/bin/env pwsh
#requires -version 7.4

<#
.SYNOPSIS
    Checks build/registry-tag-digest.ps1 against a stand-in registry that a local listener serves.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script = Join-Path (Split-Path -Parent $PSScriptRoot) 'registry-tag-digest.ps1'
$pwshPath = (Get-Process -Id $PID).Path
$testCount = 0
$listener = $null
$job = $null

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

function Get-FreePort {
    $probe = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $probe.Start()
    try { return $probe.LocalEndpoint.Port } finally { $probe.Stop() }
}

# Runs the script in a child against the stand-in registry.
function Invoke-Lookup([string]$Repository, [string]$Tag, [string]$Token) {
    $output = & $pwshPath -NoProfile -File $script -Registry "http://127.0.0.1:$port" -Repository $Repository `
        -Tag $Tag -Username user -Token $Token 2>&1 | Out-String
    return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = Get-ComparableText $output }
}

function Assert-Refused([string]$Name, [object]$Run, [string]$Fragment) {
    $found = $Run.Output.Contains($Fragment, [StringComparison]::Ordinal)
    Assert-True ($Run.ExitCode -ne 0 -and $found) $Name "exit code $($Run.ExitCode), expected '$Fragment' in: $($Run.Output)"
}

try {
    $port = Get-FreePort
    $listener = [Net.HttpListener]::new()
    $listener.Prefixes.Add("http://127.0.0.1:$port/")
    $listener.Start()
    $job = Start-ThreadJob -ArgumentList $listener -ScriptBlock {
        param($Listener)
        $basic = 'Basic ' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('user:secret'))
        while ($Listener.IsListening) {
            try { $context = $Listener.GetContext() } catch { break }
            try {
                $request = $context.Request
                $response = $context.Response
                $path = $request.Url.AbsolutePath
                if ($path -eq '/token') {
                    if (([string]$request.QueryString['scope']) -cnotmatch '^repository:[a-z/]+:pull,push\z') {
                        $response.StatusCode = 403
                    }
                    elseif ($request.Headers['Authorization'] -ne $basic) {
                        $response.StatusCode = 401
                    }
                    else {
                        $body = if (([string]$request.QueryString['scope']).Contains('ns/tokenless')) { '{}' } else { '{"token":"t"}' }
                        $bytes = [Text.Encoding]::UTF8.GetBytes($body)
                        $response.StatusCode = 200
                        $response.ContentType = 'application/json'
                        $response.ContentLength64 = $bytes.Length
                        $response.OutputStream.Write($bytes, 0, $bytes.Length)
                    }
                }
                elseif ($path -match '^/v2/ns/(?<name>[a-z]+)/manifests/0\.1\.0$') {
                    if ($request.HttpMethod -ne 'HEAD' -or $request.Headers['Authorization'] -ne 'Bearer t') {
                        $response.StatusCode = 400
                    }
                    else {
                        switch ($Matches['name']) {
                            'held' {
                                $response.StatusCode = 200
                                $response.Headers.Add('Docker-Content-Digest', 'sha256:' + ('b' * 64))
                            }
                            'broken' { $response.StatusCode = 500 }
                            'odd' {
                                $response.StatusCode = 200
                                $response.Headers.Add('Docker-Content-Digest', 'sha256:XYZ')
                            }
                            'bare' { $response.StatusCode = 200 }
                            default { $response.StatusCode = 404 }
                        }
                    }
                }
                else {
                    $response.StatusCode = 404
                }
            }
            finally { $context.Response.Close() }
        }
    }

    $run = Invoke-Lookup 'ns/held' '0.1.0' 'secret'
    Assert-True ($run.ExitCode -eq 0 -and $run.Output.Trim() -ceq ('sha256:' + ('b' * 64))) 'a held tag prints its digest' "exit code $($run.ExitCode), output: $($run.Output)"
    Pass 'a held tag prints its digest'

    $run = Invoke-Lookup 'ns/absent' '0.1.0' 'secret'
    Assert-True ($run.ExitCode -eq 0 -and $run.Output.Trim().Length -eq 0) 'a tag the registry lacks prints nothing' "exit code $($run.ExitCode), output: $($run.Output)"
    Pass 'a tag the registry lacks prints nothing'

    Assert-Refused 'another status is refused' (Invoke-Lookup 'ns/broken' '0.1.0' 'secret') 'answered 500 for ns/broken:0.1.0'
    Pass 'another status is refused'

    Assert-Refused 'a digest that isn''t sha256 is refused' (Invoke-Lookup 'ns/odd' '0.1.0' 'secret') 'not a sha256 digest'
    Pass 'a digest that isn''t sha256 is refused'

    Assert-Refused 'a missing digest is refused' (Invoke-Lookup 'ns/bare' '0.1.0' 'secret') 'not a sha256 digest'
    Pass 'a missing digest is refused'

    Assert-Refused 'a refused token request is refused' (Invoke-Lookup 'ns/held' '0.1.0' 'wrong') 'answered 401 to the token request'
    Pass 'a refused token request is refused'

    Assert-Refused 'a token answer without a token is refused' (Invoke-Lookup 'ns/tokenless' '0.1.0' 'secret') 'gave no token for ns/tokenless'
    Pass 'a token answer without a token is refused'

    $pullOnly = Invoke-WebRequest -Uri "http://127.0.0.1:$port/token?service=127.0.0.1:$port&scope=repository:ns/held:pull" `
        -SkipHttpErrorCheck
    Assert-True ([int]$pullOnly.StatusCode -eq 403) 'a token request for pull alone is refused by the stand-in' "status $([int]$pullOnly.StatusCode)"
    Pass 'a token request for pull alone is refused by the stand-in'

    Assert-Refused 'a repository name with capitals is refused' (Invoke-Lookup 'NS/Held' '0.1.0' 'secret') 'isn''t a repository name'
    Pass 'a repository name with capitals is refused'

    Assert-Refused 'a tag ending in a line break is refused' (Invoke-Lookup 'ns/held' "0.1.0`n" 'secret') 'isn''t a tag'
    Pass 'a tag ending in a line break is refused'
}
finally {
    if ($listener) { $listener.Close() }
    if ($job) {
        Stop-Job -Job $job
        Remove-Job -Job $job -Force
    }
}

Write-Host "$testCount registry-tag-digest checks passed."
