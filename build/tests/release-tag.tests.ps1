#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks build/release-tag.ps1 against a fixture git repository.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script = Join-Path $PSScriptRoot '..' 'release-tag.ps1'
$fixtureRoot = Join-Path ([System.IO.Path]::GetTempPath()) "identity-release-tag-$([guid]::NewGuid().ToString('N'))"
$testCount = 0

function Invoke-Git([string]$Repo, [string[]]$Arguments) {
    $output = @(git -C $Repo -c user.name=fixture -c user.email=fixture@example.invalid -c commit.gpgsign=false @Arguments 2>&1)
    if ($LASTEXITCODE) {
        throw "git $($Arguments -join ' ') failed with exit code ${LASTEXITCODE}: $($output -join ' ')"
    }
    return $output
}

function Add-Commit([string]$Repo, [string]$Name) {
    $null = Invoke-Git $Repo @('commit', '-q', '--allow-empty', '-m', $Name)
    return @(Invoke-Git $Repo @('rev-parse', 'HEAD'))[0]
}

function Assert-Problems(
    [string]$Name,
    [string]$Repo,
    [string]$Commit,
    [string]$Tag,
    [string]$Ref,
    [string[]]$ExpectedFragments
) {
    if ($Commit) {
        $null = Invoke-Git $Repo @('checkout', '-q', '--detach', $Commit)
    }
    $problems = @(& $script -Tag $Tag -Ref $Ref -Repository $Repo)
    if ($problems.Count -ne $ExpectedFragments.Count) {
        throw "Test '$Name' expected $($ExpectedFragments.Count) problem(s), got $($problems.Count): $($problems -join ' | ')"
    }
    for ($i = 0; $i -lt $ExpectedFragments.Count; $i++) {
        if (-not $problems[$i].Contains($ExpectedFragments[$i], [StringComparison]::Ordinal)) {
            throw "Test '$Name' expected problem $i to contain '$($ExpectedFragments[$i])', got '$($problems[$i])'."
        }
    }
    $script:testCount++
    Write-Host "PASS: $Name"
}

try {
    $repo = Join-Path $fixtureRoot 'repo'
    $null = New-Item -ItemType Directory -Path $repo
    $null = Invoke-Git $repo @('init', '-q', '-b', 'main')
    $a = Add-Commit $repo 'a'
    $b = Add-Commit $repo 'b'
    $null = Invoke-Git $repo @('checkout', '-q', '--detach', $a)
    $c = Add-Commit $repo 'c'
    $null = Invoke-Git $repo @('checkout', '-q', '--detach', $a)
    $d = Add-Commit $repo 'd'
    $null = Invoke-Git $repo @('update-ref', 'refs/remotes/origin/main', $b)
    $null = Invoke-Git $repo @('update-ref', 'refs/remotes/origin/release/v1.2', $c)
    $null = Invoke-Git $repo @('update-ref', 'refs/remotes/origin/side', $d)
    $null = Invoke-Git $repo @('update-ref', 'refs/remotes/origin/release/other', $d)

    $tag = 'v1.2.3'
    $ref = 'refs/tags/v1.2.3'

    Assert-Problems 'a tag on main has no problems' $repo $b $tag $ref @()
    Assert-Problems 'a tag on an older main commit has no problems' $repo $a $tag $ref @()
    Assert-Problems 'a tag on a release line has no problems' $repo $c $tag $ref @()
    Assert-Problems 'a tag on a side branch is reported' $repo $d $tag $ref @(
        'names a commit that neither main nor a release line holds'
    )

    foreach ($bad in @('v1.2', 'v01.2.3', '1.2.3', 'v1.2.3-rc.1', "v1.2.3`n")) {
        Assert-Problems "a malformed tag is reported alone: '$($bad.Replace("`n", '\n'))'" $repo $b $bad "refs/tags/$bad" @(
            "isn't a release tag such as v0.1.0"
        )
    }

    Assert-Problems 'a run off the tag is reported' $repo $b $tag 'refs/heads/main' @(
        'This run is on refs/heads/main, not the tag v1.2.3'
    )
    Assert-Problems 'a run off the tag on a side branch reports both' $repo $d $tag 'refs/heads/side' @(
        'This run is on refs/heads/side, not the tag v1.2.3',
        'names a commit that neither main nor a release line holds'
    )

    $plain = Join-Path $fixtureRoot 'plain'
    $null = New-Item -ItemType Directory -Path $plain
    Assert-Problems 'a folder that is not a repository is a git failure, not a verdict' $plain '' $tag $ref @(
        'git rev-parse failed with exit code'
    )

    $empty = Join-Path $fixtureRoot 'empty'
    $null = New-Item -ItemType Directory -Path $empty
    $null = Invoke-Git $empty @('init', '-q', '-b', 'main')
    Assert-Problems 'a repository with no commit is a git failure' $empty '' $tag $ref @(
        'git rev-parse failed with exit code'
    )

    Write-Host "$testCount release-tag checks passed."
}
finally {
    if (Test-Path -LiteralPath $fixtureRoot) {
        Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
    }
}
