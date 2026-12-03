#requires -Version 7.0
<#
.SYNOPSIS
Checks first-party Markdown links, images, heading anchors and reachability from the root README.
.PARAMETER Base
Also check for references to Markdown files removed since this Git revision.
#>
param([string]$Base)

Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$paths = @(git -C $root -c core.quotepath=false ls-files --cached --others --exclude-standard)
if ($LASTEXITCODE -ne 0) { throw 'Git could not list the repository files.' }
$files = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$dirs = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$pages = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
$links = [Collections.Generic.List[object]]::new()
$errorsFound = [Collections.Generic.List[string]]::new()

foreach ($path in $paths) {
    if (-not [IO.File]::Exists((Join-Path $root $path))) { continue }
    if (-not $files.Add($path)) { continue }
    $dir = [IO.Path]::GetDirectoryName($path).Replace('\', '/')
    while ($dir -and $dirs.Add($dir)) { $dir = [IO.Path]::GetDirectoryName($dir).Replace('\', '/') }
}

# ConvertFrom-Markdown loads PowerShell's bundled Markdig parser. Use GitHub heading IDs and tables.
$null = ConvertFrom-Markdown -InputObject '# Load Markdown parser'
$builder = [Markdig.MarkdownPipelineBuilder]::new()
$null = [Markdig.MarkdownExtensions]::UseAutoIdentifiers($builder, [Markdig.Extensions.AutoIdentifiers.AutoIdentifierOptions]::GitHub)
$null = [Markdig.MarkdownExtensions]::UsePipeTables($builder)
$pipeline = $builder.Build()
foreach ($file in $files) {
    if ($file.StartsWith('Packages/microsoft.playfab.sdk/')) { continue }
    $isPage = $file.EndsWith('.md', [StringComparison]::OrdinalIgnoreCase)
    if (-not $isPage -and $file -notlike '.github/ISSUE_TEMPLATE/*.y*ml') { continue }
    $text = [IO.File]::ReadAllText((Join-Path $root $file))
    if ($isPage) {
        $pages.Add($file, @{
            Anchors = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
            Edges = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        })
    } else {
        # Issue forms can contain Markdown in indented YAML block scalars.
        $text = $text -replace '(?m)^ +', ''
    }
    $doc = [Markdig.Markdown]::Parse($text, $pipeline)
    foreach ($node in [Markdig.Syntax.MarkdownObjectExtensions]::Descendants($doc)) {
        if ($isPage -and $node -is [Markdig.Syntax.HeadingBlock]) {
            $null = $pages[$file].Anchors.Add([Markdig.Renderers.Html.HtmlAttributesExtensions]::GetAttributes($node).Id)
        } elseif ($node -is [Markdig.Syntax.Inlines.LinkInline]) {
            $links.Add(@{ From = $file; Line = $node.Line + 1; Url = $node.Url; Image = $node.IsImage })
        } elseif ($node -is [Markdig.Syntax.Inlines.HtmlInline] -or $node -is [Markdig.Syntax.HtmlBlock]) {
            $html = if ($node -is [Markdig.Syntax.HtmlBlock]) { $node.Lines.ToString() } else { $node.Tag }
            foreach ($tag in [regex]::Matches($html, '(?is)<(a|img)\b[^>]*>')) {
                foreach ($attr in [regex]::Matches($tag.Value, '(?i)\s(href|src|name|id)\s*=\s*(["''])(.*?)\2')) {
                    $value = [Net.WebUtility]::HtmlDecode($attr.Groups[3].Value)
                    if ($attr.Groups[1].Value -in @('href', 'src')) {
                        $links.Add(@{ From = $file; Line = $node.Line + 1; Url = $value; Image = $tag.Groups[1].Value -eq 'img' })
                    } elseif ($isPage) { $null = $pages[$file].Anchors.Add($value) }
                }
            }
        }
    }
}

foreach ($link in $links) {
    if ($link.Url -match '^(?:[a-z][a-z0-9+.-]*:|//)') { continue }
    $parts = $link.Url -split '#', 2
    $path = [uri]::UnescapeDataString(($parts[0] -split '\?', 2)[0])
    $target = $link.From
    if ($path) {
        $parent = if ($path.StartsWith('/')) { $root } else { Split-Path (Join-Path $root $link.From) }
        $target = [IO.Path]::GetRelativePath($root, [IO.Path]::GetFullPath($path.TrimStart('/'), $parent)).Replace('\', '/').TrimEnd('/')
    }
    $location = "$($link.From):$($link.Line)"
    if ($dirs.Contains($target) -or $target -eq '.') {
        if ($link.Image) {
            $errorsFound.Add("${location}: image target is a directory: $($link.Url)")
            continue
        }
        $target = if ($target -eq '.') { 'README.md' } else { "$target/README.md" }
        if (-not $pages.ContainsKey($target)) { continue }
    } elseif (-not $files.Contains($target)) {
        $errorsFound.Add("${location}: missing target $($link.Url)")
        continue
    }
    if ($pages.ContainsKey($target)) {
        if ($parts.Count -eq 2 -and $parts[1] -and -not $pages[$target].Anchors.Contains([uri]::UnescapeDataString($parts[1]))) {
            $errorsFound.Add("${location}: missing anchor $($link.Url)")
        }
        if (-not $link.Image -and $pages.ContainsKey($link.From)) { $null = $pages[$link.From].Edges.Add($target) }
    }
}

$seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$queue = [Collections.Generic.Queue[string]]::new()
if (-not $pages.ContainsKey('README.md')) { throw 'The repository root is missing README.md.' }
$queue.Enqueue('README.md')
while ($queue.Count) {
    $page = $queue.Dequeue()
    if ($seen.Add($page)) {
        foreach ($next in $pages[$page].Edges) { $queue.Enqueue($next) }
    }
}
foreach ($page in $pages.Keys) {
    if (-not $seen.Contains($page)) { $errorsFound.Add("${page}: unreachable from README.md") }
}

if ($Base) {
    $removed = @(git -C $root -c core.quotepath=false diff --no-renames --name-only --diff-filter=D $Base -- '*.md' ':!Packages/microsoft.playfab.sdk')
    if ($LASTEXITCODE -ne 0) { throw "Git could not compare the working tree with $Base." }
    foreach ($old in $removed) {
        # Match a short reference only if it cannot refer to a page that still exists.
        $suffix = [IO.Path]::GetFileName($old)
        $prefix = [IO.Path]::GetDirectoryName($old)
        while ($prefix -and ($pages.Keys.Where({ $_ -ceq $suffix -or $_.EndsWith("/$suffix", [StringComparison]::OrdinalIgnoreCase) }, 'First'))) {
            $suffix = [IO.Path]::GetFileName($prefix) + '/' + $suffix
            $prefix = [IO.Path]::GetDirectoryName($prefix)
        }
        $pattern = '(^|[^[:alnum:]_.-])' + [regex]::Escape($suffix).Replace('/', '[/\\]') + '($|[^[:alnum:]_.-])'
        $hits = @(git -C $root grep -I -i -l -E -e $pattern -- .)
        if ($LASTEXITCODE -gt 1) { throw "Git could not check references to $old." }
        foreach ($hit in $hits) { $errorsFound.Add("${hit}: refers to removed page $old") }
    }
}
if ($errorsFound.Count) { throw ($errorsFound -join [Environment]::NewLine) }
Write-Output "Documentation check passed: $($pages.Count) pages reachable from README.md; local links and anchors resolve."
exit 0
