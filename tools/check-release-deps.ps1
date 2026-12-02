# Checks that a commit depends only on released software.
[CmdletBinding()]
param(
    [string]$SourceCommit = 'HEAD'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'shared\SdkPin.ps1')

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$dependenciesPath = $SdkRecordPath
$trackerPath = 'Assets/Plugins/GDK/GdkEdition.json'
$editionDocs = @('README.md', 'docs/building.md')

function Get-CommitText([string]$Path) {
    $text = git -C $root show "${commit}:$Path" 2>$null
    if ($LASTEXITCODE -ne 0) {
        return $null
    }
    return ($text -join "`n")
}

function Get-Edition($Value) {
    $text = "$Value"
    if ($text -match '^\d{6}$') {
        return [int]$text
    }
    return $null
}

$commit = git -C $root rev-parse --verify "$SourceCommit^{commit}" 2>$null
if ($LASTEXITCODE -ne 0) {
    throw "The commit $SourceCommit does not exist."
}

$problems = [System.Collections.Generic.List[string]]::new()

$manifestText = Get-CommitText 'Packages/manifest.json'
$recordText = Get-CommitText $dependenciesPath
$copyTree = git -C $root @(Get-SdkCopyTreeArguments $commit) 2>$null
if ($LASTEXITCODE -ne 0) {
    throw "Git cannot read $SdkCopyPath at $commit."
}
$sdk = Get-SdkSource $manifestText $recordText (ConvertFrom-SdkCopyTreeLine ($copyTree -join "`n")) $false
foreach ($problem in $sdk.Problems) {
    $problems.Add($problem)
}

# A public clone resolves only registry versions, so every other package must name one.
$manifest = $manifestText | ConvertFrom-Json -AsHashtable
foreach ($name in $manifest.dependencies.Keys | Where-Object { $_ -ne $SdkPinPackage } | Sort-Object) {
    $value = [string]$manifest.dependencies[$name]
    if ($value -match '^file:') {
        $problems.Add("Packages/manifest.json takes $name from the local path '$value'.")
    }
    elseif ($value -match '^(git\+|git@|git:|ssh:|https?:)') {
        $problems.Add("Packages/manifest.json takes $name from the URL '$value'.")
    }
}

if ($manifest.ContainsKey('scopedRegistries')) {
    foreach ($registry in @($manifest.scopedRegistries)) {
        $problems.Add("Packages/manifest.json names the scoped registry '$($registry.name)' at $($registry.url).")
    }
}

$dependencies = $recordText | ConvertFrom-Json
$minimum = Get-Edition $dependencies.minimumGdkEdition
if ($null -eq $minimum) {
    $problems.Add("$dependenciesPath needs minimumGdkEdition as six digits, such as 260400.")
}

if ($null -ne $minimum) {
    $trackerText = Get-CommitText $trackerPath
    $tracked = if ($null -ne $trackerText) { Get-Edition ($trackerText | ConvertFrom-Json).GdkEdition } else { $null }
    if ($tracked -ne $minimum) {
        $problems.Add("$trackerPath names GDK edition '$tracked', not the minimum GDK edition $minimum. " +
            "Fix: set it to { `"GdkEdition`": $minimum } and commit it, or change minimumGdkEdition in $dependenciesPath.")
    }

    foreach ($doc in $editionDocs) {
        $docText = Get-CommitText $doc
        if ($null -eq $docText -or $docText -notmatch "edition $minimum\b") {
            $problems.Add("$doc does not name the minimum GDK edition as 'edition $minimum'.")
        }
    }
}

$short = $commit.Substring(0, 8)
if ($problems.Count -gt 0) {
    Write-Host "Release dependencies of ${short}: FAIL"
    $problems | ForEach-Object { Write-Host "- $_" }
    exit 1
}

Write-Host "Release dependencies of ${short}: PASS"
exit 0
