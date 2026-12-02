#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks that a publishing run is on a release tag whose commit main or a release line holds.

.DESCRIPTION
    This repository's own publishing workflows, publish-packages.yml and publish-openapi.yml, run it first (ADR-1302,
    ADR-1505): a run publishes only when its tag is a release tag, its ref is that tag, and the tagged commit, which is
    the checkout's HEAD, is held by origin/main or an origin/release/v* line, so only reviewed code publishes. A git
    failure is reported as one, never as a commit off the lines.

    Outputs one string per problem, and nothing when clean, in this order:
    - a tag that isn't a release tag such as v0.1.0, which ends the check;
    - a ref that isn't the tag's ref, refs/tags/<tag>;
    - a git rev-parse or git for-each-ref that fails, or a git merge-base that fails other than by finding the commit
      off a line, each of which ends the check;
    - a tagged commit that neither main nor a release line holds.

.PARAMETER Tag
    The release's tag, such as v0.1.0.

.PARAMETER Ref
    The run's ref, github.ref in a workflow.

.PARAMETER Repository
    The checkout, whose HEAD is the tagged commit and whose refs/remotes/origin/main and refs/remotes/origin/release/v*
    are the protected lines. Defaults to the repository root.

.EXAMPLE
    ./build/release-tag.ps1 -Tag v0.1.0 -Ref refs/tags/v0.1.0
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Tag,
    [Parameter(Mandatory)][string]$Ref,
    [string]$Repository = (Split-Path -Parent $PSScriptRoot)
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ($Tag -cnotmatch '^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z') {
    "The tag input, '$Tag', isn't a release tag such as v0.1.0."
    return
}

if ($Ref -cne "refs/tags/$Tag") {
    "This run is on $Ref, not the tag ${Tag}: run it with Use workflow from set to the tag $Tag."
}

$head = @(git -C $Repository rev-parse --verify 'HEAD^{commit}' 2>&1)
if ($LASTEXITCODE) {
    "git rev-parse failed with exit code ${LASTEXITCODE}: $($head -join ' ')"
    return
}

$lines = @(git -C $Repository for-each-ref --format='%(refname)' refs/remotes/origin/main 'refs/remotes/origin/release/v*' 2>&1)
if ($LASTEXITCODE) {
    "git for-each-ref failed with exit code ${LASTEXITCODE}: $($lines -join ' ')"
    return
}

foreach ($line in $lines) {
    $null = git -C $Repository merge-base --is-ancestor $head[0] $line 2>&1
    if ($LASTEXITCODE -eq 0) {
        return
    }
    if ($LASTEXITCODE -ne 1) {
        "git merge-base failed with exit code $LASTEXITCODE for ${line}."
        return
    }
}

"The tag $Tag names a commit that neither main nor a release line holds: tag a commit that is."
