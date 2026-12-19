#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks that the comment and Markdown paragraphs a change touches are filled to 120 columns.

.DESCRIPTION
    A paragraph is filled when each line carries as many words as fit within 120 columns: no line runs past 120
    columns, and no line, except the last of its paragraph, leaves room for the next line's first word. The width is
    one for C# /// comments, TypeScript JSDoc, // comments in either language and Markdown prose. CSharpier and
    Prettier format code at 100 columns and never rewrap a comment or a Markdown paragraph, so this check decides what
    a formatter leaves open (ADR-1515).

    The check covers *.cs files under src/, hosts/, analyzers/ and tests/, *.ts and *.tsx files under frontend/, and
    every *.md file but frontend/AGENTS.md, which turbo writes, and those the project template owns, which keep the
    template's layout: the files under .claude/agents/, .claude/commands/, .github/agents/, .github/prompts/,
    .github/skills/, .template/ and docs/decisions/project-template/, CLAUDE.md, changelog.d/README.md,
    docs/best-practices-criteria.md, .claude/rules/csharp.md, .claude/rules/csharp-tests.md and the csharp,
    csharp-tests and project-template instruction files. It skips a path with a bin, obj, Migrations, node_modules,
    dist, storybook-static, coverage, test-results or vendor folder.

    A doc-comment paragraph is a run of doc lines that read as one block of prose. A blank doc line, a line that holds
    only an opening tag, a line that ends with a closing tag, a line that starts or closes a block tag (<para>,
    </param>, <list> and the like in C#; @tag, a list item or a table row in TypeScript) and every line of a <code>
    block or a fenced code block end it. A single-line /** ... */ comment is a paragraph of its own.

    A // paragraph is a run of // lines at one indent; a /// line is none. A blank // line, a line whose text starts
    with white space or holds two spaces in a row, a directive (text that starts with <, #, @, eslint-,
    prettier-ignore, biome-ignore or ReSharper), the header's Copyright and SPDX-License-Identifier lines, a citation
    line (See ADR-NNNN or See <owner>/<repo> ADR-NNNN) and every line of a fenced code block end it, and a list item
    or a table row starts a new one. In C#, a line inside a raw string literal is no comment.

    A Markdown paragraph is a paragraph, a list item or a blockquote's paragraph, read after the front matter. A blank
    line, a heading, a table row, a line that starts with <, a link reference definition, a callout's [!NOTE] line, a
    thematic break, every line of a fenced code block or an HTML comment, an indented code block that follows a blank
    line and, in a decision record docs/decisions/NNNN-*.md, a metadata line of its header above its first second-level
    heading, such as - **Status:** Accepted, which build/adr-index.ps1 reads whole, end it, a list item starts a new
    one, and a line that ends with a hard break (two spaces or a backslash) is its last.

    The check judges the paragraphs a change touches: a paragraph is touched when any of its lines differs between the
    working tree and the merge base of HEAD and -Base, when a deletion removed lines right before or after one of its
    lines, or when its file is untracked. -All judges every paragraph.

    Outputs one string per problem, sorted ordinally by path and then by line, and nothing when clean:
    - a line longer than 120 characters, unless its text is one token, such as a long <see cref="..."/> or a Markdown
      link, or it is the <param name="cancellationToken"> sentence or a <response> line;
    - a line, not the last of its paragraph, that leaves room for the next line's first word.

    -Fix reflows each touched paragraph that has a problem, then outputs the problems that remain. A reflow takes the
    paragraph's tokens in order, keeps a <c>...</c> element, a tag, a {@...} inline tag, a Markdown link and a backtick
    code span whole, and fills each line with as many tokens as fit within 120 columns. The first line keeps its own
    prefix and the leading white space of its text, and a continuation line takes the second line's prefix and leading
    white space, or a one-line Markdown list item's continuation indent. A single-line /** ... */ comment over 120
    columns becomes an opening line, filled * lines and a closing line. A // or Markdown paragraph whose reflow would
    start a line with a word that opens a block, such as a list marker, stays as written. Every other line stays
    byte-for-byte, and a file keeps its line endings and final newline and is written as UTF-8 without a byte order
    mark.

.PARAMETER Root
    The repository root. Defaults to the parent of the build/ directory.

.PARAMETER Base
    The commit-ish whose merge base with HEAD the changes are measured from. Defaults to origin/main.

.PARAMETER Path
    Repository-relative files (with / or \ separators) to keep. Every other file is skipped.

.PARAMETER All
    Judges every paragraph of every file in scope, instead of the paragraphs the change touches.

.PARAMETER Fix
    Reflows each judged paragraph that has a problem, writes the file, and outputs the problems that remain.

.EXAMPLE
    ./build/doc-comment-fill.ps1

.EXAMPLE
    ./build/doc-comment-fill.ps1 -Path src/NCode.Identity.Time/TimerPeriod.cs -Base origin/main

.EXAMPLE
    ./build/doc-comment-fill.ps1 -Path src/NCode.Identity.Time/TimerPeriod.cs -Fix

.EXAMPLE
    ./build/doc-comment-fill.ps1 -Path docs/README.md -Fix
#>
[CmdletBinding()]
param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot),
    [string]$Base = 'origin/main',
    [string[]]$Path,
    [switch]$All,
    [switch]$Fix
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$Root = [IO.Path]::GetFullPath($Root)
$maxWidth = 120
$kindNames = @{ cs = 'doc-comment'; ts = 'doc-comment'; slash = 'comment'; md = 'Markdown' }

$skippedSegments = [System.Collections.Generic.HashSet[string]]::new(
    [string[]]@('bin', 'obj', 'Migrations', 'node_modules', 'dist', 'storybook-static', 'coverage', 'test-results', 'vendor'),
    [StringComparer]::Ordinal)
$scopePattern = '^(?:(?:src|hosts|analyzers|tests)/.+\.cs|frontend/.+\.tsx?)$'
$unjudgedMarkdown = '^(?:\.claude/(?:agents|commands)/|\.github/(?:agents|prompts|skills)/|\.template/|docs/decisions/project-template/|CLAUDE\.md$|changelog\.d/README\.md$|\.claude/rules/csharp(?:-tests)?\.md$|\.github/instructions/(?:csharp|csharp-tests|project-template)\.instructions\.md$|docs/best-practices-criteria\.md$|frontend/AGENTS\.md$)'

$hunkHeader = [regex]::new('^@@ -\d+(?:,\d+)? \+(\d+)(?:,(\d+))? @@')
$csDocLine = [regex]::new('^\s*/// ?(.*)$')
$tokens = @{
    cs = [regex]::new('(?:<c>.*?</c>|<[^>]*>|[^\s<])+')
    ts = [regex]::new('(?:\{@[^}]*\}|`[^`]*`|\S)+')
    slash = [regex]::new('(?:`[^`]*`|\S)+')
    md = [regex]::new('(?:!?\[[^\]]*\](?:\([^)\s]*\)|\[[^\]]*\])?|``.*?``|`[^`]*`|\S)+')
}
$tsOpen = [regex]::new('^\s*/\*\*')
$tsMiddle = [regex]::new('^\s*\*(?: (.*)|$)')
$csOpeningTagOnly = '^<[A-Za-z]+(\s[^>]*)?>$'
$csClosingTagEnd = '</(summary|remarks|returns|para|param|typeparam|exception|item|description|value|response|list|code|term|example|listheader)>$'
$csBlockTagStart = '^(?:</?(?:summary|remarks|returns|para|list|item|description|term|value|example|code|listheader)\b|</?(?:param|typeparam|exception|inheritdoc|response|seealso|include)\b)'
$tsBlockStart = '^(?:@|- |\* |\+ |\d+[.)] |\||<)'
$slashLine = [regex]::new('^(\s*)//(?!/) ?(.*)$')
$slashKeep = '^(?:\s|<|#|@|eslint-|prettier-ignore|biome-ignore|ReSharper |Copyright\b|SPDX-License-Identifier:|See (?:[\w.-]+/[\w.-]+ )?ADR-\d)|\S  '
$slashBlockStart = '^(?:[-*+] |\d+[.)] |\|)'
$lineStartWord = @{
    slash = '^(?:[-*+]|\d+[.)]|[|<#@].*)$'
    md = '^(?:[-*+]|\d{1,9}[.)]|#{1,6}|[>|<].*|\[!.*|[-*_=]{3,})$'
}
$mdQuote = [regex]::new('^(?: {0,3}> ?)+')
$mdListItem = [regex]::new('^( *)([-*+]|\d{1,9}[.)]) +(?=\S)')
$mdFence = [regex]::new('^ *(`{3,}|~{3,})')
$mdKeep = '^ {0,3}(?:#{1,6}(?: |$)|\||<|\[[^\]]+\]:|\[!\w+\]$|(?:[-*_=] *){3,}$)'
# A metadata line of a decision record's header, such as `- **Status:** Accepted`, which build/adr-index.ps1 reads whole.
$mdRecordMetadata = '^- \*\*[^*:]+:\*\*'

function Invoke-Git {
    param([string[]]$Arguments, [string]$Failure)
    $output = & git -C $Root -c core.quotepath=false @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw $Failure
    }
    $lines = [System.Collections.Generic.List[string]]::new()
    foreach ($line in @($output)) {
        if ($line) {
            $lines.Add([string]$line)
        }
    }
    return $lines.ToArray()
}

function Get-FileKind([string]$RelativePath) {
    foreach ($segment in $RelativePath.Split('/')) {
        if ($skippedSegments.Contains($segment)) {
            return $null
        }
    }
    if ($RelativePath.EndsWith('.md', [StringComparison]::Ordinal)) {
        if ($RelativePath -cmatch $unjudgedMarkdown) {
            return $null
        }
        return 'md'
    }
    if ($RelativePath -cnotmatch $scopePattern) {
        return $null
    }
    if ($RelativePath.EndsWith('.cs', [StringComparison]::Ordinal)) {
        return 'cs'
    }
    return 'ts'
}

function New-DocLine(
    [int]$Index, [int]$Block, [string]$Text, [int]$Width, [bool]$Single, [string]$Prefix, [string]$Suffix) {
    return [pscustomobject]@{
        Index        = $Index
        Block        = $Block
        Text         = $Text
        Width        = $Width
        Single       = $Single
        Code         = $false
        Prefix       = $Prefix
        Suffix       = $Suffix
        Continuation = $Prefix
        Quote        = ''
        ListItem     = $false
        HardBreak    = $false
    }
}

# The /// lines of a C# file. A block is a run of consecutive /// lines; a <code> element is code, ends included.
function Get-CSharpDocLines([string[]]$Lines) {
    $records = [System.Collections.Generic.List[object]]::new()
    $block = 0
    $previous = -2
    $inCode = $false
    for ($i = 0; $i -lt $Lines.Length; $i++) {
        $match = $csDocLine.Match($Lines[$i])
        if (-not $match.Success) {
            continue
        }
        if ($i -ne $previous + 1) {
            $block++
            $inCode = $false
        }
        $previous = $i
        $text = $match.Groups[1].Value.TrimEnd()
        $prefix = $Lines[$i].Substring(0, $match.Groups[1].Index)
        $record = New-DocLine $i $block $text $Lines[$i].TrimEnd().Length $false $prefix ''
        if (-not $inCode -and $text.TrimStart().StartsWith('<code', [StringComparison]::Ordinal)) {
            $inCode = $true
        }
        if ($inCode) {
            $record.Code = $true
            if ($text.EndsWith('</code>', [StringComparison]::Ordinal)) {
                $inCode = $false
            }
        }
        $records.Add($record)
    }
    return $records
}

# The lines of the /** ... */ blocks of a TypeScript file. A fenced code block is code, fences included.
function Get-TypeScriptDocLines([string[]]$Lines) {
    $records = [System.Collections.Generic.List[object]]::new()
    $block = 0
    $i = 0
    while ($i -lt $Lines.Length) {
        $line = $Lines[$i]
        $open = $tsOpen.Match($line)
        if (-not $open.Success) {
            $i++
            continue
        }
        $block++
        $blockRecords = [System.Collections.Generic.List[object]]::new()
        $closeAt = $line.IndexOf('*/', $open.Length - 1, [StringComparison]::Ordinal)
        if ($closeAt -ge 0) {
            $content = if ($closeAt -gt $open.Length) { $line.Substring($open.Length, $closeAt - $open.Length) } else { '' }
            $skip = if ($content.StartsWith(' ', [StringComparison]::Ordinal)) { 1 } else { 0 }
            $text = $content.Substring($skip).TrimEnd()
            $prefixLength = $open.Length + $skip
            $suffix = $line.Substring($prefixLength + $text.Length).TrimEnd()
            $blockRecords.Add((New-DocLine $i $block $text $line.TrimEnd().Length $true $line.Substring(0, $prefixLength) $suffix))
            $i++
        }
        else {
            $content = $line.Substring($open.Length)
            $skip = if ($content.StartsWith(' ', [StringComparison]::Ordinal)) { 1 } else { 0 }
            $prefixLength = $open.Length + $skip
            $record = New-DocLine $i $block $content.Substring($skip).TrimEnd() $line.TrimEnd().Length $false `
                $line.Substring(0, $prefixLength) ''
            $record.Continuation = $line.Substring(0, $open.Length - 3) + ' * '
            $blockRecords.Add($record)
            $i++
            while ($i -lt $Lines.Length) {
                $line = $Lines[$i]
                $closeAt = $line.IndexOf('*/', [StringComparison]::Ordinal)
                $body = if ($closeAt -ge 0) { $line.Substring(0, $closeAt) } else { $line }
                $star = $tsMiddle.Match($body)
                if ($star.Success) {
                    $prefixLength = if ($star.Groups[1].Success) { $star.Groups[1].Index } else { $star.Length }
                    $content = $star.Groups[1].Value
                }
                elseif ($closeAt -ge 0) {
                    $prefixLength = 0
                    $content = $body
                }
                else {
                    $prefixLength = $line.Length
                    $content = ''
                }
                $text = $content.TrimEnd()
                $suffix = if ($closeAt -ge 0) { $line.Substring($prefixLength + $text.Length).TrimEnd() } else { '' }
                $blockRecords.Add((New-DocLine $i $block $text $line.TrimEnd().Length $false $line.Substring(0, $prefixLength) $suffix))
                $i++
                if ($closeAt -ge 0) {
                    break
                }
            }
        }
        $inFence = $false
        foreach ($record in $blockRecords) {
            if ($record.Text.TrimStart().StartsWith('```', [StringComparison]::Ordinal)) {
                $record.Code = $true
                $inFence = -not $inFence
            }
            elseif ($inFence) {
                $record.Code = $true
            }
            $records.Add($record)
        }
    }
    return $records
}

# The // comment lines of a C# or TypeScript file, /// lines excepted. A block is a run of consecutive // lines at one
# indent. A line whose text starts with white space or holds two spaces in a row, a directive and a fenced code block
# are code. In C#, a line inside a raw string literal is no comment.
function Get-SlashCommentLines([string[]]$Lines, [bool]$IsCSharp) {
    $records = [System.Collections.Generic.List[object]]::new()
    $block = 0
    $previous = -2
    $previousIndent = ''
    $inFence = $false
    $inRawString = $false
    for ($i = 0; $i -lt $Lines.Length; $i++) {
        $line = $Lines[$i]
        if ($IsCSharp -and ([regex]::Matches($line, '"{3,}').Count % 2) -eq 1) {
            $inRawString = -not $inRawString
            continue
        }
        if ($inRawString) {
            continue
        }
        $match = $slashLine.Match($line)
        if (-not $match.Success) {
            continue
        }
        $indent = $match.Groups[1].Value
        if ($i -ne $previous + 1 -or $indent -cne $previousIndent) {
            $block++
            $inFence = $false
        }
        $previous = $i
        $previousIndent = $indent
        $text = $match.Groups[2].Value.TrimEnd()
        $record = New-DocLine $i $block $text $line.TrimEnd().Length $false $line.Substring(0, $match.Groups[2].Index) ''
        if ($text.StartsWith('```', [StringComparison]::Ordinal)) {
            $record.Code = $true
            $inFence = -not $inFence
        }
        elseif ($inFence -or $text -cmatch $slashKeep) {
            $record.Code = $true
        }
        $records.Add($record)
    }
    return $records
}

# The prose lines of a Markdown file: each line of a paragraph, a list item or a blockquote. A blank line, a heading, a
# table row, an HTML line, a link reference definition, a callout's marker, a thematic break, a fenced or indented
# code block, an HTML comment, the front matter and, when $DecisionRecord is set, a metadata line of the record's
# header are none, so each ends a block.
function Get-MarkdownLines([string[]]$Lines, [bool]$DecisionRecord) {
    $records = [System.Collections.Generic.List[object]]::new()
    $block = 0
    $inBlock = $false
    $fence = ''
    $inComment = $false
    $start = 0
    $inHeader = $DecisionRecord
    if ($Lines.Length -gt 0 -and $Lines[0] -ceq '---') {
        for ($j = 1; $j -lt $Lines.Length; $j++) {
            if ($Lines[$j] -ceq '---') {
                $start = $j + 1
                break
            }
        }
    }
    for ($i = $start; $i -lt $Lines.Length; $i++) {
        $line = $Lines[$i]
        $quote = $mdQuote.Match($line).Value
        $content = $line.Substring($quote.Length)
        $wasInBlock = $inBlock
        $inBlock = $false
        if ($fence) {
            $close = $mdFence.Match($content)
            if ($close.Success -and $close.Groups[1].Value[0] -eq $fence[0] -and
                $close.Groups[1].Value.Length -ge $fence.Length -and $content.Trim() -ceq $close.Groups[1].Value) {
                $fence = ''
            }
            continue
        }
        $open = $mdFence.Match($content)
        if ($open.Success) {
            $fence = $open.Groups[1].Value
            continue
        }
        if ($inComment) {
            $inComment = -not $content.Contains('-->', [StringComparison]::Ordinal)
            continue
        }
        if ($content.TrimStart().StartsWith('<!--', [StringComparison]::Ordinal)) {
            $inComment = -not $content.Contains('-->', [StringComparison]::Ordinal)
            continue
        }
        if ($inHeader -and $content.StartsWith('## ', [StringComparison]::Ordinal)) {
            $inHeader = $false
        }
        if ($content.Trim().Length -eq 0 -or $content.TrimEnd() -cmatch $mdKeep -or
            ($inHeader -and $content -cmatch $mdRecordMetadata)) {
            continue
        }
        $item = $mdListItem.Match($content)
        $indent = $content.Substring(0, $content.Length - $content.TrimStart().Length)
        if (-not $item.Success -and -not $wasInBlock -and $indent.Length -ge 4) {
            continue
        }
        $prefix = $quote + $(if ($item.Success) { $item.Value } else { $indent })
        if (-not $wasInBlock) {
            $block++
        }
        $rest = $line.Substring($prefix.Length)
        $record = New-DocLine $i $block $rest.TrimEnd() $line.TrimEnd().Length $false $prefix ''
        if ($item.Success) {
            $record.Continuation = $quote + (' ' * $item.Length)
        }
        $record.Quote = $quote
        $record.ListItem = $item.Success
        $record.HardBreak = $rest.EndsWith('  ', [StringComparison]::Ordinal) -or $rest.EndsWith('\', [StringComparison]::Ordinal)
        if ($rest.EndsWith('  ', [StringComparison]::Ordinal)) {
            $record.Suffix = $rest.Substring($record.Text.Length)
        }
        $records.Add($record)
        $inBlock = $true
    }
    return $records
}

function Test-Joinable([object]$Previous, [object]$Next, [string]$Kind) {
    if ($Previous.Block -ne $Next.Block -or $Next.Index -ne $Previous.Index + 1) {
        return $false
    }
    if ($Previous.Code -or $Next.Code -or $Previous.Text.Length -eq 0 -or $Next.Text.Length -eq 0) {
        return $false
    }
    $nextText = $Next.Text.TrimStart()
    if ($Kind -ceq 'ts') {
        if ($Previous.Single -or $Next.Single) {
            return $false
        }
        return $nextText -cnotmatch $tsBlockStart
    }
    if ($Kind -ceq 'slash') {
        return $nextText -cnotmatch $slashBlockStart
    }
    if ($Kind -ceq 'md') {
        return -not $Previous.HardBreak -and -not $Next.ListItem -and $Previous.Quote -ceq $Next.Quote
    }
    return -not ($Previous.Text.TrimStart() -cmatch $csOpeningTagOnly) -and
        -not ($Previous.Text -cmatch $csClosingTagEnd) -and
        -not ($nextText -cmatch $csBlockTagStart)
}

function Get-FirstToken([string]$Text, [string]$Kind) {
    $match = $tokens[$Kind].Match($Text.TrimStart())
    if ($match.Success) {
        return $match.Value
    }
    return $null
}

function Test-OverLongExempt([object]$Record, [string]$Kind) {
    $trimmed = $Record.Text.Trim()
    $match = $tokens[$Kind].Match($trimmed)
    if ($match.Success -and $match.Length -eq $trimmed.Length) {
        return $true
    }
    if ($Kind -cne 'cs') {
        return $false
    }
    return $trimmed.Contains('<param name="cancellationToken">', [StringComparison]::Ordinal) -or
        $trimmed.StartsWith('<response', [StringComparison]::Ordinal)
}

# The problems of one paragraph, a list of consecutive joinable doc lines: the line index and message of each.
function Get-ParagraphProblems([object[]]$Paragraph, [string]$Kind) {
    $found = [System.Collections.Generic.List[object]]::new()
    for ($k = 0; $k -lt $Paragraph.Length; $k++) {
        $record = $Paragraph[$k]
        if ($record.Width -gt $maxWidth) {
            if (-not (Test-OverLongExempt $record $Kind)) {
                $message = "a $($kindNames[$Kind]) line runs past 120 columns; reflow its paragraph."
                $found.Add([pscustomobject]@{ Index = $record.Index; Message = $message })
            }
        }
        elseif ($k -lt $Paragraph.Length - 1) {
            $next = $Paragraph[$k + 1]
            $word = Get-FirstToken $next.Text $Kind
            if ($null -ne $word -and $record.Width + 1 + $word.Length -le $maxWidth) {
                $message = "a $($kindNames[$Kind]) line leaves room for the next line's first word; fill its paragraph."
                $found.Add([pscustomobject]@{ Index = $record.Index; Message = $message })
            }
        }
    }
    return $found
}

# The doc lines of a file grouped into paragraphs, each kept when any of its lines is touched.
function Get-TouchedParagraphs([object[]]$Records, [string]$Kind, [object]$Touched) {
    $paragraphs = [System.Collections.Generic.List[object]]::new()
    $paragraph = [System.Collections.Generic.List[object]]::new()
    $paragraphTouched = $false
    foreach ($record in $Records) {
        $endsParagraph = $record.Code -or $record.Text.Length -eq 0
        if ($paragraph.Count -gt 0 -and
            ($endsParagraph -or -not (Test-Joinable $paragraph[$paragraph.Count - 1] $record $Kind))) {
            if ($paragraphTouched) {
                $paragraphs.Add([pscustomobject]@{ Lines = $paragraph.ToArray(); Kind = $Kind })
            }
            $paragraph.Clear()
            $paragraphTouched = $false
        }
        if ($endsParagraph) {
            continue
        }
        $paragraph.Add($record)
        if ($null -eq $Touched -or $Touched[$record.Index + 1]) {
            $paragraphTouched = $true
        }
    }
    if ($paragraph.Count -gt 0 -and $paragraphTouched) {
        $paragraphs.Add([pscustomobject]@{ Lines = $paragraph.ToArray(); Kind = $Kind })
    }
    return $paragraphs
}

# The touched paragraphs of every kind a file holds, in the order of their first lines.
function Get-FileParagraphs([object]$State) {
    $all = [System.Collections.Generic.List[object]]::new()
    foreach ($set in $State.Sets) {
        foreach ($paragraph in @(Get-TouchedParagraphs $set.Records $set.Kind $State.Touched)) {
            $all.Add($paragraph)
        }
    }
    return @($all | Sort-Object -Stable { $_.Lines[0].Index })
}

function Get-LeadingWhiteSpace([string]$Text) {
    return $Text.Substring(0, $Text.Length - $Text.TrimStart().Length)
}

# The lines a paragraph is rewritten to: its tokens filled greedily to 120 columns. A single-line /** ... */ comment
# becomes a three-part block, and a Markdown paragraph's last line keeps the trailing spaces of its hard break, which
# count toward no width. Returns $null when the tokens do not cover the paragraph's text, so a reflow cannot drop any
# of it, or when a // comment or Markdown line would start with a word that opens a block.
function Get-FilledLines([object[]]$Paragraph, [string]$Kind, [string]$Indent) {
    $token = $tokens[$Kind]
    $words = [System.Collections.Generic.List[string]]::new()
    foreach ($record in $Paragraph) {
        $covered = [System.Text.StringBuilder]::new()
        foreach ($match in $token.Matches($record.Text)) {
            $words.Add($match.Value)
            $null = $covered.Append($match.Value)
        }
        if (($covered.ToString() -replace '\s', '') -cne ($record.Text -replace '\s', '')) {
            return $null
        }
    }
    if ($words.Count -eq 0) {
        return $null
    }

    $first = $Paragraph[0]
    $single = $first.Single
    $firstIndent = Get-LeadingWhiteSpace $first.Text
    $firstPrefix = if ($single) { "$Indent * " } else { $first.Prefix }
    if ($Paragraph.Length -gt 1) {
        $continuation = $Paragraph[1].Prefix + (Get-LeadingWhiteSpace $Paragraph[1].Text)
    }
    else {
        $continuation = if ($single) { "$Indent * " } else { $first.Continuation }
        $continuation += $firstIndent
        if ($Kind -ceq 'ts' -and $first.Text.TrimStart() -cmatch '^(?:[-*+] |\d+[.)] )') {
            $continuation += '  '
        }
    }
    if (-not $single -and $Kind -cne 'md') {
        $words[$words.Count - 1] += $Paragraph[$Paragraph.Length - 1].Suffix
    }

    $filled = [System.Collections.Generic.List[string]]::new()
    if ($single) {
        $filled.Add("$Indent/**")
    }
    $current = $firstPrefix + $firstIndent
    $isEmpty = $true
    foreach ($word in $words) {
        if ($isEmpty) {
            $current += $word
            $isEmpty = $false
        }
        elseif ($current.Length + 1 + $word.Length -le $maxWidth) {
            $current += ' ' + $word
        }
        else {
            if ($lineStartWord.ContainsKey($Kind) -and $word -cmatch $lineStartWord[$Kind]) {
                return $null
            }
            $filled.Add($current)
            $current = $continuation + $word
        }
    }
    if ($Kind -ceq 'md') {
        $current += $Paragraph[$Paragraph.Length - 1].Suffix
    }
    $filled.Add($current)
    if ($single) {
        $filled.Add("$Indent */")
    }
    return , $filled.ToArray()
}

# The file's lines with every touched paragraph that has a problem refilled, or $null when no line changes.
function Get-RepairedLines([string[]]$Lines, [object[]]$Paragraphs) {
    $repaired = [System.Collections.Generic.List[string]]::new()
    $position = 0
    foreach ($paragraph in $Paragraphs) {
        if (@(Get-ParagraphProblems $paragraph.Lines $paragraph.Kind).Count -eq 0) {
            continue
        }
        $start = $paragraph.Lines[0].Index
        $end = $paragraph.Lines[$paragraph.Lines.Length - 1].Index
        $filled = Get-FilledLines $paragraph.Lines $paragraph.Kind (Get-LeadingWhiteSpace $Lines[$start])
        if ($null -eq $filled -or ($filled -join "`n") -ceq ($Lines[$start..$end] -join "`n")) {
            continue
        }
        for ($n = $position; $n -lt $start; $n++) {
            $repaired.Add($Lines[$n])
        }
        $repaired.AddRange([string[]]$filled)
        $position = $end + 1
    }
    if ($position -eq 0) {
        return $null
    }
    for ($n = $position; $n -lt $Lines.Length; $n++) {
        $repaired.Add($Lines[$n])
    }
    return , $repaired.ToArray()
}

# A file's text, lines, doc-line records and touched lines, or $null when it holds no doc line.
function Read-DocFile([string]$FullPath, [string]$RelativePath, [string]$FileKind, [bool]$AllLines, [string]$MergeBase) {
    $text = [IO.File]::ReadAllText($FullPath)
    if ($FileKind -cne 'md' -and $text.IndexOf('//', [StringComparison]::Ordinal) -lt 0 -and
        $text.IndexOf('/**', [StringComparison]::Ordinal) -lt 0) {
        return $null
    }
    $lines = [regex]::Split($text, '\r?\n')
    $sets = [System.Collections.Generic.List[object]]::new()
    if ($FileKind -ceq 'md') {
        $sets.Add([pscustomobject]@{ Kind = 'md'; Records = @(Get-MarkdownLines $lines ($RelativePath -cmatch '^docs/decisions/[0-9]{4}-[^/]+\.md\z')) })
    }
    elseif ($FileKind -ceq 'ts') {
        $sets.Add([pscustomobject]@{ Kind = 'ts'; Records = @(Get-TypeScriptDocLines $lines) })
        $sets.Add([pscustomobject]@{ Kind = 'slash'; Records = @(Get-SlashCommentLines $lines $false) })
    }
    else {
        $sets.Add([pscustomobject]@{ Kind = 'cs'; Records = @(Get-CSharpDocLines $lines) })
        $sets.Add([pscustomobject]@{ Kind = 'slash'; Records = @(Get-SlashCommentLines $lines $true) })
    }
    if (@($sets | Where-Object { $_.Records.Count -gt 0 }).Count -eq 0) {
        return $null
    }

    # $null marks every line as touched; otherwise a 1-based flag per line.
    $touched = $null
    if (-not $AllLines) {
        $touched = [bool[]]::new($lines.Length + 2)
        $diff = @(Invoke-Git -Arguments @('diff', '-U0', '--no-color', '--no-renames', $MergeBase, '--', $RelativePath) `
            -Failure "git diff of '$RelativePath' failed.")
        foreach ($diffLine in $diff) {
            $header = $hunkHeader.Match($diffLine)
            if (-not $header.Success) {
                continue
            }
            $start = [int]$header.Groups[1].Value
            $count = if ($header.Groups[2].Success) { [int]$header.Groups[2].Value } else { 1 }
            # A pure deletion (+N,0) leaves no line of its own: it touches the lines on either side of it, N and N + 1,
            # so a paragraph it shortens is judged again.
            if ($count -eq 0) {
                foreach ($n in @($start, ($start + 1))) {
                    if ($n -ge 1 -and $n -le $lines.Length) {
                        $touched[$n] = $true
                    }
                }
                continue
            }
            for ($n = $start; $n -lt $start + $count -and $n -lt $touched.Length; $n++) {
                $touched[$n] = $true
            }
        }
    }

    return [pscustomobject]@{
        Text    = $text
        Lines   = $lines
        Sets    = $sets.ToArray()
        Touched = $touched
    }
}

$selectedPaths = $null
if ($PSBoundParameters.ContainsKey('Path')) {
    $selectedPaths = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($item in $Path) {
        if (-not [string]::IsNullOrWhiteSpace($item)) {
            $full = [IO.Path]::GetFullPath($item, $Root)
            $null = $selectedPaths.Add([IO.Path]::GetRelativePath($Root, $full).Replace('\', '/'))
        }
    }
}

# Each candidate file, keyed by its repository-relative path: true when every line of it is touched.
$candidates = [ordered]@{}
$mergeBase = $null
if ($All) {
    foreach ($name in @(Invoke-Git -Arguments @('ls-files', '--cached', '--others', '--exclude-standard') `
                -Failure 'git ls-files failed.')) {
        $candidates[$name] = $true
    }
}
else {
    $baseFailure = "Cannot find the merge base of HEAD and '$Base'. Fetch it first (git fetch origin)."
    $mergeBases = @(Invoke-Git -Arguments @('merge-base', 'HEAD', $Base) -Failure $baseFailure)
    if ($mergeBases.Count -eq 0) {
        throw $baseFailure
    }
    $mergeBase = $mergeBases[0].Trim()
    foreach ($name in @(Invoke-Git -Arguments @('diff', '--name-only', '--diff-filter=AM', '--no-renames', $mergeBase) `
                -Failure "git diff against '$mergeBase' failed.")) {
        $candidates[$name] = $false
    }
    foreach ($name in @(Invoke-Git -Arguments @('ls-files', '--others', '--exclude-standard') `
                -Failure 'git ls-files failed.')) {
        $candidates[$name] = $true
    }
}

$files = [string[]]@($candidates.Keys)
[Array]::Sort($files, [StringComparer]::Ordinal)

$problems = [System.Collections.Generic.List[string]]::new()
foreach ($relative in $files) {
    $fileKind = Get-FileKind $relative
    if ($null -eq $fileKind) {
        continue
    }
    if ($null -ne $selectedPaths -and -not $selectedPaths.Contains($relative)) {
        continue
    }
    $fullPath = Join-Path $Root $relative
    if (-not (Test-Path -LiteralPath $fullPath -PathType Leaf)) {
        continue
    }

    $state = Read-DocFile $fullPath $relative $fileKind $candidates[$relative] $mergeBase
    if ($null -eq $state) {
        continue
    }

    if ($Fix) {
        $repaired = Get-RepairedLines $state.Lines (Get-FileParagraphs $state)
        if ($null -ne $repaired) {
            $newline = if ($state.Text.Contains("`r`n", [StringComparison]::Ordinal)) { "`r`n" } else { "`n" }
            [IO.File]::WriteAllText($fullPath, ($repaired -join $newline), [System.Text.UTF8Encoding]::new($false))
            $state = Read-DocFile $fullPath $relative $fileKind $candidates[$relative] $mergeBase
            if ($null -eq $state) {
                continue
            }
        }
    }

    foreach ($paragraph in @(Get-FileParagraphs $state)) {
        foreach ($problem in @(Get-ParagraphProblems $paragraph.Lines $paragraph.Kind)) {
            $problems.Add("${relative}($($problem.Index + 1)): $($problem.Message)")
        }
    }
}

$problems
