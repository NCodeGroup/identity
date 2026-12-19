#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks build/doc-comment-fill.ps1 against fixture git repositories.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$checker = Join-Path $PSScriptRoot '..' 'doc-comment-fill.ps1'
$fixtureRoot = Join-Path ([System.IO.Path]::GetTempPath()) "identity-doc-comment-fill-$([guid]::NewGuid().ToString('N'))"
$testCount = 0
$overLong = 'a doc-comment line runs past 120 columns'
$underFilled = "a doc-comment line leaves room for the next line's first word"

function Invoke-Git([string]$Repository, [string[]]$Arguments) {
    $output = & git -C $Repository @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "git $($Arguments -join ' ') failed in '$Repository'."
    }
    return $output
}

function Write-FixtureFile([string]$Path, [string]$Text) {
    $null = [System.IO.Directory]::CreateDirectory((Split-Path -Parent $Path))
    [System.IO.File]::WriteAllText($Path, $Text, [System.Text.UTF8Encoding]::new($false))
}

# Lines joined with LF endings and a final newline.
function New-Text([string[]]$Lines) {
    return ($Lines -join "`n") + "`n"
}

# Text of exactly $Length characters: words of up to eight letters separated by single spaces.
function New-Prose([int]$Length) {
    $text = ('abcdefgh ' * ([int][math]::Ceiling($Length / 9.0) + 1)).Substring(0, $Length)
    if ($text.EndsWith(' ')) {
        $text = $text.Substring(0, $Length - 1) + 'x'
    }
    return $text
}

# Returns $Count words of eight letters separated by single spaces.
function New-Words([int]$Count) {
    return (@('abcdefgh') * $Count) -join ' '
}

# Returns the line after checking that it runs past 120 columns.
function Assert-Longer([string]$Line) {
    if ($Line.Length -le 120) {
        throw "Fixture line is $($Line.Length) characters, not more than 120: $Line"
    }
    return $Line
}

# A C# file whose doc comment starts on line 3, after the namespace and a blank line.
function New-CSharp([string[]]$DocLines = @(), [string]$Declaration = 'public sealed class Widget { }') {
    return New-Text (@('namespace A;', '') + $DocLines + @($Declaration))
}

function Save-Commit([string]$Repository) {
    $null = Invoke-Git $Repository @('add', '-A')
    $null = Invoke-Git $Repository @(
        '-c', 'user.name=fixture', '-c', 'user.email=fixture@example.invalid', 'commit', '-q', '-m', 'fixture')
}

# Creates a git repository with one commit of the given files (relative path -> text) and returns its path.
function New-Repository([string]$Name, [hashtable]$Files) {
    $repository = Join-Path $fixtureRoot $Name
    $null = [System.IO.Directory]::CreateDirectory($repository)
    $null = Invoke-Git $repository @('init', '-q')
    $null = Invoke-Git $repository @('config', 'core.autocrlf', 'false')
    $null = Invoke-Git $repository @('config', 'commit.gpgsign', 'false')
    foreach ($relative in $Files.Keys) {
        Write-FixtureFile (Join-Path $repository $relative) $Files[$relative]
    }
    Save-Commit $repository
    return $repository
}

function Assert-Problems(
    [string]$Name, [string]$Repository, [string[]]$ExpectedFragments, [hashtable]$Parameters = @{}) {
    $arguments = @{ Root = $Repository; Base = 'HEAD' }
    foreach ($key in $Parameters.Keys) {
        $arguments[$key] = $Parameters[$key]
    }
    $problems = @(& $checker @arguments)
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

# Asserts that the file holds exactly the expected text, as UTF-8 without a byte order mark.
function Assert-FileText([string]$Name, [string]$Repository, [string]$RelativePath, [string]$Expected) {
    $fullPath = Join-Path $Repository $RelativePath
    $bytes = [System.IO.File]::ReadAllBytes($fullPath)
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
        throw "Test '$Name' expected '$RelativePath' without a byte order mark."
    }
    $actual = [System.IO.File]::ReadAllText($fullPath)
    if ($actual -cne $Expected) {
        throw "Test '$Name' expected '$RelativePath' to hold:`n$Expected`nbut it holds:`n$actual"
    }
    $script:testCount++
    Write-Host "PASS: $Name"
}

$underFilledCSharp = New-CSharp @(
    '/// <summary>',
    '/// A short first line.',
    '/// A second line that continues it.',
    '/// </summary>')
$underFilledTypeScript = New-Text @(
    '/**',
    ' * A short first line.',
    ' * A second line that continues it.',
    ' */',
    'export const widget = 1;')

try {
    $repository = New-Repository 'filled' @{ 'src/A/Widget.cs' = New-CSharp }
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') (New-CSharp @(
            '/// <summary>',
            "/// $(New-Prose 116)",
            '/// A closing sentence.',
            '/// </summary>'))
    Assert-Problems 'a filled C# summary has no problems' $repository @()

    $repository = New-Repository 'under-filled' @{ 'src/A/Widget.cs' = New-CSharp }
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') $underFilledCSharp
    Assert-Problems 'an under-filled C# line is reported' $repository @("src/A/Widget.cs(4): $underFilled")

    $repository = New-Repository 'over-long' @{ 'src/A/Widget.cs' = New-CSharp }
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') (New-CSharp @(
            '/// <summary>',
            "/// $(New-Prose 117)",
            '/// </summary>'))
    Assert-Problems 'a C# line over 120 columns is reported' $repository @("src/A/Widget.cs(4): $overLong")

    $repository = New-Repository 'exempt' @{ 'src/A/Widget.cs' = New-CSharp }
    $cancellation = 'A token that cancels the call when the caller no longer waits for the long running work to finish.'
    $response = 'The tenant exists, and the body holds the tenant with every one of its settings and each of its members.'
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') (New-CSharp @(
            '/// <summary>',
            '/// Runs the work.',
            '/// </summary>',
            (Assert-Longer "/// <param name=`"cancellationToken`">$cancellation</param>"),
            (Assert-Longer "/// <response code=`"200`">$response</response>"),
            '/// <remarks>',
            (Assert-Longer '/// <see cref="Widget.Run(System.Threading.CancellationToken, System.String, System.Int32, System.Boolean, System.Object)"/>'),
            '/// </remarks>'))
    Assert-Problems 'the cancellationToken sentence, a response line and a lone see element are not reported' $repository @()

    $oldParagraph = @(
        '/// <summary>',
        '/// Old short line one.',
        '/// Old short line two.',
        '/// </summary>')
    $repository = New-Repository 'untouched' @{ 'src/A/Widget.cs' = New-CSharp $oldParagraph }
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') (New-CSharp $oldParagraph 'public sealed class Widget { public int X; }')
    Assert-Problems 'an old under-filled paragraph that no changed line touches is not reported' $repository @()
    Assert-Problems 'an old under-filled paragraph is reported with -All' $repository @("src/A/Widget.cs(4): $underFilled") @{ All = $true }

    $paragraph = @(
        '/// <summary>',
        "/// $(New-Prose 116)",
        '/// An old short line.',
        '/// Last line.',
        '/// </summary>')
    $repository = New-Repository 'edited-paragraph' @{ 'src/A/Widget.cs' = New-CSharp $paragraph }
    $paragraph[3] = '/// Last line, edited.'
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') (New-CSharp $paragraph)
    Assert-Problems 'an old under-filled line in a paragraph with an edited line is reported' $repository @(
        "src/A/Widget.cs(5): $underFilled")

    $paragraph = @(
        '/// <summary>',
        "/// $(New-Prose 100)",
        '/// Internationalization is a first word too long to fit on the line above it.',
        '/// Last line.',
        '/// </summary>')
    $repository = New-Repository 'deleted-line' @{ 'src/A/Widget.cs' = New-CSharp $paragraph }
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') (New-CSharp @($paragraph[0], $paragraph[1], $paragraph[3], $paragraph[4]))
    Assert-Problems 'a deletion that leaves the line before it under-filled is reported' $repository @(
        "src/A/Widget.cs(4): $underFilled")

    $repository = New-Repository 'boundaries' @{ 'src/A/Widget.cs' = New-CSharp }
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') (New-CSharp @(
            '/// <summary>',
            '/// First paragraph.',
            '/// <para>',
            '/// Second paragraph.',
            '/// </para>',
            '/// <code>',
            '/// var a = 1;',
            '/// var b = 2;',
            '/// </code>',
            '/// </summary>',
            '/// <param name="a">The a.</param>',
            '/// <param name="b">The b.</param>',
            '/// <returns>The result.</returns>'))
    Assert-Problems 'para, param and code boundaries end a C# paragraph' $repository @()

    $repository = New-Repository 'block-tags' @{ 'src/A/Widget.cs' = New-CSharp }
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') (New-CSharp @(
            '/// <summary>',
            '/// Runs the work.',
            '/// </summary>',
            '/// <typeparam name="T">',
            '/// The type.',
            '/// </typeparam>',
            '/// <param name="c">',
            '/// The c.',
            '/// </param>',
            '/// <exception cref="System.InvalidOperationException">',
            '/// Thrown when the work cannot run.',
            '/// </exception>',
            '/// <returns>The result.</returns>'))
    Assert-Problems 'a closing param, typeparam or exception tag on its own line ends a C# paragraph' $repository @()

    $repository = New-Repository 'typescript' @{ 'frontend/web/src/widget.ts' = "export const widget = 1;`n" }
    Write-FixtureFile (Join-Path $repository 'frontend/web/src/widget.ts') $underFilledTypeScript
    Assert-Problems 'an under-filled TypeScript JSDoc line is reported' $repository @(
        "frontend/web/src/widget.ts(2): $underFilled")

    $repository = New-Repository 'typescript-list' @{ 'frontend/web/src/widget.ts' = "export const widget = 1;`n" }
    Write-FixtureFile (Join-Path $repository 'frontend/web/src/widget.ts') (New-Text @(
            '/**',
            ' * Applies the filter:',
            " * - $(New-Prose 113)",
            ' *   continues here.',
            ' * @param value the value.',
            ' * @returns the result.',
            ' */',
            'export const widget = 1;'))
    Assert-Problems 'a list item with an indented continuation and a tag line are not reported' $repository @()

    $repository = New-Repository 'typescript-fence' @{ 'frontend/web/src/widget.ts' = "export const widget = 1;`n" }
    Write-FixtureFile (Join-Path $repository 'frontend/web/src/widget.ts') (New-Text @(
            '/**',
            ' * Usage:',
            ' * ```ts',
            ' * const a = 1;',
            ' * const b = 2;',
            ' * ```',
            ' */',
            'export const widget = 1;'))
    Assert-Problems 'a fenced code block is not reported' $repository @()

    $repository = New-Repository 'typescript-single' @{ 'frontend/web/src/widget.ts' = "export const widget = 1;`n" }
    Write-FixtureFile (Join-Path $repository 'frontend/web/src/widget.ts') (New-Text @(
            "/** $(New-Prose 115) */",
            '/** A short note. */',
            'export const widget = 1;'))
    Assert-Problems 'a single-line JSDoc over 120 columns is reported and a short one is not' $repository @(
        "frontend/web/src/widget.ts(1): $overLong")

    $repository = New-Repository 'untracked' @{ 'src/A/Widget.cs' = New-CSharp }
    Write-FixtureFile (Join-Path $repository 'src/A/Fresh.cs') $underFilledCSharp
    Write-FixtureFile (Join-Path $repository 'frontend/web/src/fresh.ts') $underFilledTypeScript
    Assert-Problems 'every line of an untracked file is checked' $repository @(
        "frontend/web/src/fresh.ts(2): $underFilled",
        "src/A/Fresh.cs(4): $underFilled")

    $repository = New-Repository 'skipped' @{ 'src/A/Widget.cs' = New-CSharp }
    foreach ($relative in @('src/A/bin/X.cs', 'src/A/obj/X.cs', 'src/A/Migrations/X.cs', 'tools/Out.cs')) {
        Write-FixtureFile (Join-Path $repository $relative) $underFilledCSharp
    }
    foreach ($folder in @('node_modules/p', 'dist', 'storybook-static', 'coverage', 'test-results')) {
        Write-FixtureFile (Join-Path $repository "frontend/web/$folder/x.ts") $underFilledTypeScript
    }
    Write-FixtureFile (Join-Path $repository 'src/A/Control.cs') $underFilledCSharp
    Assert-Problems 'generated, ignored and out-of-scope paths are skipped' $repository @(
        "src/A/Control.cs(4): $underFilled")

    $repository = New-Repository 'path' @{ 'src/A/One.cs' = New-CSharp; 'src/A/Two.cs' = New-CSharp }
    Write-FixtureFile (Join-Path $repository 'src/A/One.cs') $underFilledCSharp
    Write-FixtureFile (Join-Path $repository 'src/A/Two.cs') $underFilledCSharp
    Assert-Problems 'without -Path every changed file is reported in path order' $repository @(
        "src/A/One.cs(4): $underFilled",
        "src/A/Two.cs(4): $underFilled")
    Assert-Problems '-Path keeps the named file' $repository @("src/A/Two.cs(4): $underFilled") @{ Path = 'src/A/Two.cs' }
    Assert-Problems '-Path accepts backslash separators' $repository @("src/A/One.cs(4): $underFilled") @{ Path = 'src\A\One.cs' }

    $repository = New-Repository 'committed' @{ 'src/A/Widget.cs' = New-CSharp }
    $baseCommit = (Invoke-Git $repository @('rev-parse', 'HEAD') | Select-Object -First 1).Trim()
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') $underFilledCSharp
    Save-Commit $repository
    Assert-Problems 'a committed change is reported against the base commit' $repository @(
        "src/A/Widget.cs(4): $underFilled") @{ Base = $baseCommit }
    Assert-Problems 'a committed change is not reported against HEAD' $repository @()

    $repository = New-Repository 'crlf' @{ 'src/A/Widget.cs' = New-CSharp }
    $crlf = (New-CSharp @(
            '/// <summary>',
            "/// $(New-Prose 116)",
            '/// A closing sentence.',
            '/// </summary>')).Replace("`n", "`r`n")
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') $crlf
    Assert-Problems 'a CRLF line ending is not part of a line width' $repository @()

    $repository = New-Repository 'missing-base' @{ 'src/A/Widget.cs' = New-CSharp }
    # A child process, so the checker's throw stays in it. A wrapped error is joined onto one line.
    $output = (& pwsh -NoProfile -NonInteractive -File $checker -Root $repository -Base 'refs/heads/missing' 2>&1 | Out-String)
    if ($LASTEXITCODE -eq 0) {
        throw 'Test ''a missing merge base fails'' expected a non-zero exit code.'
    }
    $expected = "Cannot find the merge base of HEAD and 'refs/heads/missing'. Fetch it first (git fetch origin)."
    if (-not (($output -replace '\r?\n\s+\|\s?', ' ') -replace '\s+', ' ').Contains($expected, [StringComparison]::Ordinal)) {
        throw "Test 'a missing merge base fails' expected '$expected', got '$output'."
    }
    $testCount++
    Write-Host 'PASS: a missing merge base fails with a fetch hint'

    # -Fix: the tests assert the exact text afterwards. Each word is eight letters, so the line widths are plain sums.
    $repository = New-Repository 'fix-summary' @{ 'src/A/Widget.cs' = New-CSharp }
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') (New-CSharp @(
            '/// <summary>',
            "/// $(New-Words 3)",
            "/// $(New-Words 9) <see cref=`"A.B`"/>",
            "/// $(New-Words 10) <c>a b</c>",
            "/// $(New-Words 4)",
            '/// </summary>'))
    Assert-Problems '-Fix leaves nothing to report after a reflow' $repository @() @{ Fix = $true }
    Assert-FileText 'an under-filled C# summary becomes the greedy fill, keeping see and c elements whole' $repository 'src/A/Widget.cs' (
        New-CSharp @(
            '/// <summary>',
            "/// $(New-Words 12)",
            "/// <see cref=`"A.B`"/> $(New-Words 10)",
            "/// <c>a b</c> $(New-Words 4)",
            '/// </summary>'))
    Assert-Problems 'the check reports nothing after -Fix' $repository @()

    $repository = New-Repository 'fix-param' @{ 'src/A/Widget.cs' = New-CSharp }
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') (New-CSharp @(
            "/// <param name=`"x`">$(New-Words 5)",
            "/// $(New-Words 9)",
            "/// $(New-Words 6) abcdefgh</param>"))
    Assert-Problems '-Fix on a param paragraph leaves nothing to report' $repository @() @{ Fix = $true }
    Assert-FileText 'a param paragraph keeps its tag on the first line and its closing tag after the last word' $repository 'src/A/Widget.cs' (
        New-CSharp @(
            "/// <param name=`"x`">$(New-Words 11)",
            "/// $(New-Words 9) abcdefgh</param>"))
    Assert-Problems 'the check reports nothing after -Fix on a param paragraph' $repository @()

    $repository = New-Repository 'fix-list' @{ 'frontend/web/src/widget.ts' = "export const widget = 1;`n" }
    Write-FixtureFile (Join-Path $repository 'frontend/web/src/widget.ts') (New-Text @(
            '/**',
            ' * Applies the filter:',
            " * - $(New-Words 2)",
            " *   $(New-Words 8)",
            " *   $(New-Words 8)",
            ' * @returns the result.',
            ' */',
            'export const widget = 1;'))
    Assert-Problems '-Fix on a TypeScript list item leaves nothing to report' $repository @() @{ Fix = $true }
    Assert-FileText 'a TypeScript list item is refilled with its two-space continuation indent' $repository 'frontend/web/src/widget.ts' (
        New-Text @(
            '/**',
            ' * Applies the filter:',
            " * - $(New-Words 12)",
            " *   $(New-Words 6)",
            ' * @returns the result.',
            ' */',
            'export const widget = 1;'))
    Assert-Problems 'the check reports nothing after -Fix on a TypeScript list item' $repository @()

    $repository = New-Repository 'fix-single' @{ 'frontend/web/src/widget.ts' = "export const widget = 1;`n" }
    Write-FixtureFile (Join-Path $repository 'frontend/web/src/widget.ts') (New-Text @(
            "/** $(New-Words 20) */",
            '/** A short note. */',
            'export const widget = 1;'))
    Assert-Problems '-Fix on a single-line JSDoc leaves nothing to report' $repository @() @{ Fix = $true }
    Assert-FileText 'a single-line JSDoc over 120 columns becomes a three-part block' $repository 'frontend/web/src/widget.ts' (
        New-Text @(
            '/**',
            " * $(New-Words 13)",
            " * $(New-Words 7)",
            ' */',
            '/** A short note. */',
            'export const widget = 1;'))

    $oldBlocks = @(
        '/// <summary>',
        '/// Old short line one.',
        '/// Old short line two.',
        '/// </summary>',
        '/// <code>',
        '/// var a = 1;',
        '/// var b = 2;',
        '/// </code>',
        'public sealed class Widget { }',
        '')
    $repository = New-Repository 'fix-untouched' @{ 'src/A/Widget.cs' = New-Text (@('namespace A;', '') + $oldBlocks) }
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') (New-Text (@('namespace A;', '') + $oldBlocks + @(
                '/// <summary>',
                '/// New short line one.',
                '/// New short line two.',
                '/// </summary>',
                '/// <code>',
                '/// var c = 3;',
                '/// var d = 4;',
                '/// </code>',
                'public sealed class Other { }')))
    Assert-Problems '-Fix on a file with an old paragraph leaves nothing to report' $repository @() @{ Fix = $true }
    Assert-FileText 'only the touched paragraph is refilled; an untouched paragraph and code blocks stay as written' $repository 'src/A/Widget.cs' (
        New-Text (@('namespace A;', '') + $oldBlocks + @(
                '/// <summary>',
                '/// New short line one. New short line two.',
                '/// </summary>',
                '/// <code>',
                '/// var c = 3;',
                '/// var d = 4;',
                '/// </code>',
                'public sealed class Other { }')))
    Assert-Problems 'the untouched paragraph is still reported with -All' $repository @(
        "src/A/Widget.cs(4): $underFilled") @{ All = $true }

    $repository = New-Repository 'fix-fence' @{ 'frontend/web/src/widget.ts' = "export const widget = 1;`n" }
    Write-FixtureFile (Join-Path $repository 'frontend/web/src/widget.ts') (New-Text @(
            '/**',
            ' * Usage first line.',
            ' * Usage second line.',
            ' * ```ts',
            ' * const a = 1;',
            ' * const b = 2;',
            ' * ```',
            ' * Closing first line.',
            ' * Closing second line.',
            ' */',
            'export const widget = 1;'))
    Assert-Problems '-Fix on paragraphs around a fenced block leaves nothing to report' $repository @() @{ Fix = $true }
    Assert-FileText 'a fenced block stays as written between two refilled paragraphs' $repository 'frontend/web/src/widget.ts' (
        New-Text @(
            '/**',
            ' * Usage first line. Usage second line.',
            ' * ```ts',
            ' * const a = 1;',
            ' * const b = 2;',
            ' * ```',
            ' * Closing first line. Closing second line.',
            ' */',
            'export const widget = 1;'))

    $repository = New-Repository 'fix-path' @{ 'src/A/One.cs' = New-CSharp; 'src/A/Two.cs' = New-CSharp }
    Write-FixtureFile (Join-Path $repository 'src/A/One.cs') $underFilledCSharp
    Write-FixtureFile (Join-Path $repository 'src/A/Two.cs') $underFilledCSharp
    Assert-Problems '-Fix with -Path reports only what remains in the named file' $repository @() @{
        Fix  = $true
        Path = 'src/A/Two.cs'
    }
    Assert-FileText '-Fix with -Path refills the named file' $repository 'src/A/Two.cs' (New-CSharp @(
            '/// <summary>',
            '/// A short first line. A second line that continues it.',
            '/// </summary>'))
    Assert-FileText '-Fix with -Path leaves the other files unchanged' $repository 'src/A/One.cs' $underFilledCSharp
    Assert-Problems 'the other file is still reported after -Fix with -Path' $repository @(
        "src/A/One.cs(4): $underFilled")

    $repository = New-Repository 'fix-crlf' @{ 'src/A/Widget.cs' = New-CSharp }
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') $underFilledCSharp.Replace("`n", "`r`n")
    Assert-Problems '-Fix on a CRLF file leaves nothing to report' $repository @() @{ Fix = $true }
    Assert-FileText 'a CRLF file keeps its line endings' $repository 'src/A/Widget.cs' (New-CSharp @(
            '/// <summary>',
            '/// A short first line. A second line that continues it.',
            '/// </summary>')).Replace("`n", "`r`n")

    $uncovered = New-CSharp @(
        '/// <summary>',
        '/// A short first line <see',
        '/// cref="A"/> that continues it.',
        '/// </summary>')
    $repository = New-Repository 'fix-uncovered' @{ 'src/A/Widget.cs' = New-CSharp }
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') $uncovered
    Assert-Problems '-Fix leaves a paragraph whose text its tokens do not cover and reports it' $repository @(
        "src/A/Widget.cs(4): $underFilled") @{ Fix = $true }
    Assert-FileText 'a paragraph whose text its tokens do not cover stays as written' $repository 'src/A/Widget.cs' $uncovered

    $commentOverLong = 'a comment line runs past 120 columns'
    $commentUnderFilled = "a comment line leaves room for the next line's first word"

    $repository = New-Repository 'comment-under-filled' @{ 'src/A/Widget.cs' = New-CSharp }
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') (New-CSharp @(
            '// A short first line.',
            '// A second line that continues it.'))
    Assert-Problems 'an under-filled C# // line is reported' $repository @("src/A/Widget.cs(3): $commentUnderFilled")

    $repository = New-Repository 'comment-over-long' @{ 'frontend/web/src/widget.ts' = "export const widget = 1;`n" }
    Write-FixtureFile (Join-Path $repository 'frontend/web/src/widget.ts') (New-Text @(
            "// $(New-Prose 118)",
            'export const widget = 1;'))
    Assert-Problems 'a TypeScript // line over 120 columns is reported' $repository @(
        "frontend/web/src/widget.ts(1): $commentOverLong")

    $repository = New-Repository 'comment-kept' @{ 'src/A/Widget.cs' = New-CSharp }
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') (New-Text @(
            '// Copyright (c) NCode Group',
            '// SPDX-License-Identifier: Apache-2.0',
            '',
            'namespace A;',
            '',
            '// See ADR-1515.',
            (Assert-Longer '// See NCodeGroup/Jose ADR-1389: https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1389-one-algorithm-name.md'),
            '// ReSharper disable once UseCollectionExpression',
            '// TBSRequest  ::= SEQUENCE { requestList SEQUENCE OF Request }',
            '//     var sample = Widget.Create();',
            '// A short line at the top level.',
            '    // A short line at another indent.',
            'public sealed class Widget',
            '{',
            '    public const string Source = """',
            '        // A short first line.',
            '        // A second line that continues it.',
            '        """;',
            '}'))
    Assert-Problems 'a header, a citation, a directive, aligned or indented text, another indent and a raw string are not judged' $repository @()

    $repository = New-Repository 'comment-fix' @{ 'src/A/Widget.cs' = New-CSharp }
    $classLines = @('public sealed class Widget', '{', '    public int X;', '}')
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') (New-Text (@(
                '// Copyright (c) NCode Group',
                '// SPDX-License-Identifier: Apache-2.0',
                '',
                'namespace A;',
                '',
                '    // A short first line.',
                '    // A second line that continues it.',
                "    // $(New-Words 13)") + $classLines))
    Assert-Problems '-Fix on a // paragraph leaves nothing to report' $repository @() @{ Fix = $true }
    Assert-FileText 'a // paragraph is refilled at its indent, and the header stays as written' $repository 'src/A/Widget.cs' (
        New-Text (@(
                '// Copyright (c) NCode Group',
                '// SPDX-License-Identifier: Apache-2.0',
                '',
                'namespace A;',
                '',
                "    // A short first line. A second line that continues it. $(New-Words 6)",
                "    // $(New-Words 7)") + $classLines))

    $markdownOverLong = 'a Markdown line runs past 120 columns'
    $markdownUnderFilled = "a Markdown line leaves room for the next line's first word"

    $repository = New-Repository 'markdown-paragraph' @{ 'docs/guide.md' = "# Guide`n" }
    Write-FixtureFile (Join-Path $repository 'docs/guide.md') (New-Text @(
            '# Guide',
            '',
            'A short first line.',
            'A second line that continues it.',
            '',
            (New-Prose 121)))
    Assert-Problems 'an under-filled and an over-long Markdown line are reported' $repository @(
        "docs/guide.md(3): $markdownUnderFilled",
        "docs/guide.md(6): $markdownOverLong")

    $repository = New-Repository 'markdown-kept' @{ 'docs/guide.md' = "# Guide`n" }
    $link = '[a link whose text and target run past the room a line has](https://example.com/' + ('segment/' * 8) + 'page)'
    Write-FixtureFile (Join-Path $repository 'docs/guide.md') (New-Text @(
            '---',
            "description: $(New-Prose 125)",
            '---',
            '',
            "# $(New-Prose 125)",
            '',
            "| $(New-Prose 125) |",
            '| --- |',
            '',
            '```text',
            (New-Prose 125),
            'short',
            '```',
            '',
            'A line that ends with a hard break.  ',
            'A short line after it.',
            '',
            'A short line before a link.',
            (Assert-Longer $link),
            '',
            "[reference]: https://example.com/$(New-Prose 120)",
            '<details>',
            '',
            '> [!NOTE]',
            '> A short quoted line.',
            '',
            '    an indented code line',
            '    another indented code line'))
    Assert-Problems 'front matter, a heading, a table, code, a hard break, a lone link, a definition, HTML and a callout are not judged' $repository @()

    $repository = New-Repository 'markdown-blocks' @{ 'docs/guide.md' = "# Guide`n" }
    Write-FixtureFile (Join-Path $repository 'docs/guide.md') (New-Text @(
            '- A short item.',
            '- Another short item.',
            '  1. A nested short item.',
            '- An item whose first line is short,',
            '  and whose second line continues it.',
            '',
            '> A short quoted line,',
            '> and a second quoted line.'))
    Assert-Problems 'each list item is a paragraph, and an item or a blockquote spread over short lines is reported' $repository @(
        "docs/guide.md(4): $markdownUnderFilled",
        "docs/guide.md(7): $markdownUnderFilled")

    $repository = New-Repository 'markdown-fix' @{ 'docs/guide.md' = "# Guide`n" }
    Write-FixtureFile (Join-Path $repository 'docs/guide.md') (New-Text @(
            '# Guide',
            '',
            "- $(New-Words 14)",
            '',
            "> $(New-Words 14)",
            '> A short quoted line.'))
    Assert-Problems '-Fix on a list item and a blockquote leaves nothing to report' $repository @() @{ Fix = $true }
    Assert-FileText 'a list item and a blockquote are refilled with their prefixes' $repository 'docs/guide.md' (New-Text @(
            '# Guide',
            '',
            "- $(New-Words 13)",
            '  abcdefgh',
            '',
            "> $(New-Words 13)",
            '> abcdefgh A short quoted line.'))

    $repository = New-Repository 'markdown-skipped' @{ 'docs/guide.md' = "# Guide`n" }
    $underFilledMarkdown = New-Text @('A short first line.', 'A second line that continues it.')
    # One path for each alternative of $unjudgedMarkdown in build/doc-comment-fill.ps1, then one in a vendor folder.
    foreach ($relative in @(
            '.claude/agents/planner.md', '.claude/commands/plan.md',
            '.github/agents/planner.agent.md', '.github/prompts/plan.prompt.md', '.github/skills/plan/SKILL.md',
            '.template/README.md', 'docs/decisions/project-template/0001-a.md', 'CLAUDE.md', 'changelog.d/README.md',
            '.claude/rules/csharp.md', '.claude/rules/csharp-tests.md',
            '.github/instructions/csharp.instructions.md', '.github/instructions/csharp-tests.instructions.md',
            '.github/instructions/project-template.instructions.md', 'docs/best-practices-criteria.md',
            'frontend/AGENTS.md', 'brand/vendor/notes.md')) {
        Write-FixtureFile (Join-Path $repository $relative) $underFilledMarkdown
    }
    Assert-Problems 'template-owned, tool-written and vendored Markdown is not judged' $repository @()

    $risky = New-Text @('A short line.', "$(New-Words 11) abcdef - tail")
    $repository = New-Repository 'markdown-fix-marker' @{ 'docs/guide.md' = "# Guide`n" }
    Write-FixtureFile (Join-Path $repository 'docs/guide.md') $risky
    Assert-Problems '-Fix leaves a Markdown paragraph whose reflow would start a line with a list marker' $repository @(
        "docs/guide.md(1): $markdownUnderFilled") @{ Fix = $true }
    Assert-FileText 'a Markdown paragraph whose reflow would start a line with a list marker stays as written' $repository 'docs/guide.md' $risky

    $repository = New-Repository 'markdown-hard-break' @{ 'docs/guide.md' = "# Guide`n" }
    Write-FixtureFile (Join-Path $repository 'docs/guide.md') (New-Text @(
            'A short first line.',
            'A line that ends with a hard break.  ',
            'A line after the break.',
            '',
            'A short line.',
            "$(New-Prose 106)  ",
            'A line after the second break.'))
    Assert-Problems 'an under-filled Markdown paragraph that ends in a hard break is reported' $repository @(
        "docs/guide.md(1): $markdownUnderFilled",
        "docs/guide.md(5): $markdownUnderFilled")
    Assert-Problems '-Fix on a Markdown paragraph that ends in a hard break leaves nothing to report' $repository @() @{ Fix = $true }
    Assert-FileText 'a refilled Markdown paragraph keeps its hard break, which counts toward no width' $repository 'docs/guide.md' (New-Text @(
            'A short first line. A line that ends with a hard break.  ',
            'A line after the break.',
            '',
            "A short line. $(New-Prose 106)  ",
            'A line after the second break.'))

    $oldComment = @('// An old short line.', '// Another old short line.')
    $oldMarkdown = @('# Guide', '', 'An old short line.', 'Another old short line.')
    $repository = New-Repository 'all-comment-markdown' @{
        'docs/guide.md'   = New-Text $oldMarkdown
        'src/A/Widget.cs' = New-CSharp $oldComment
    }
    Write-FixtureFile (Join-Path $repository 'docs/guide.md') (New-Text ($oldMarkdown + @('', '## Usage')))
    Write-FixtureFile (Join-Path $repository 'src/A/Widget.cs') (New-CSharp $oldComment 'public sealed class Widget { public int X; }')
    Assert-Problems 'an old under-filled // or Markdown paragraph that no changed line touches is not reported' $repository @()
    Assert-Problems 'an old under-filled // and Markdown paragraph are reported with -All' $repository @(
        "docs/guide.md(3): $markdownUnderFilled",
        "src/A/Widget.cs(3): $commentUnderFilled") @{ All = $true }

    $metadata = Assert-Longer "- **Conflicts with:** [project-template ADR-0141](project-template/0141-a.md), tracked in $(New-Words 9)"
    $repository = New-Repository 'markdown-record-header' @{
        'docs/decisions/1001-a.md' = New-Text @('# 1001. A', '', '- **Status:** Accepted', '- **Conflicts with:** old', '', '## Context', '', '- **Rule:** old')
        'docs/guide.md'            = New-Text @('- **Conflicts with:** old')
    }
    Write-FixtureFile (Join-Path $repository 'docs/decisions/1001-a.md') (New-Text @(
            '# 1001. A', '', '- **Status:** Accepted', $metadata, '', '## Context', '',
            '- **Rule:** A short first line.', '  A second line that continues it.'))
    Write-FixtureFile (Join-Path $repository 'docs/guide.md') (New-Text @($metadata))
    Assert-Problems 'a metadata line of a decision record header keeps its line, and only there' $repository @(
        "docs/decisions/1001-a.md(8): $markdownUnderFilled",
        "docs/guide.md(1): $markdownOverLong")
    Assert-Problems '-Fix refills the body of a decision record and a guide' $repository @() @{ Fix = $true }
    Assert-FileText '-Fix leaves the metadata lines of a decision record header as written' $repository 'docs/decisions/1001-a.md' (New-Text @(
            '# 1001. A', '', '- **Status:** Accepted', $metadata, '', '## Context', '',
            '- **Rule:** A short first line. A second line that continues it.'))

    Write-Host "$testCount doc-comment-fill checks passed."
}
finally {
    if (Test-Path -LiteralPath $fixtureRoot) {
        Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
    }
}
