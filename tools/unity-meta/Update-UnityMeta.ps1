<#
.SYNOPSIS
Creates the missing Unity .meta files of NetRumble's assets, or checks them.

.DESCRIPTION
Unity needs a .meta file for each file and folder in a package. Unity writes them only for packages
that it can change. Packages from a Git URL, a tarball or a registry are read-only, so their .meta
files must be in the repository.

The script walks the package folder. It skips the names that Unity ignores: names that start with a
dot, names that end with a tilde, the name "cvs", and names that end with ".tmp".
For each file or folder that has no .meta file, it writes one with a new random GUID and the importer
for the file type. It never changes or deletes an existing .meta file.

The script fails when a .meta file has no asset (an orphan), when a .meta file has no valid GUID,
or when two .meta files share a GUID. It also fails when it does not know the importer for a new file.

.PARAMETER Root
The folder to walk. The default is the Assets folder of this repository.

.PARAMETER Check
Change nothing. Also fail when a .meta file is missing.

.EXAMPLE
pwsh -File tools/unity-meta/Update-UnityMeta.ps1

.EXAMPLE
powershell -File tools/unity-meta/Update-UnityMeta.ps1 -Check
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [switch]$Check
)

Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

# Windows PowerShell 5.1 does not set $PSScriptRoot while it evaluates param defaults.
if (-not $Root) { $Root = Join-Path $PSScriptRoot '..\..\Assets' }
$Root = [IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Root))

$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$MetaSuffix = '.meta'
$PackageManifestName = 'package.json'
$FileExistsHResult = -2147024816
$GuidPattern = [regex]'(?m)^guid:\s*([0-9a-fA-F]{32})\s*$'

$CommonImporterLines = @('  externalObjects: {}', '  userData: ', '  assetBundleName: ', '  assetBundleVariant: ')
$ImporterLines = @{
    Folder                              = @('folderAsset: yes', 'DefaultImporter:') + $CommonImporterLines
    MonoImporter                        = @('MonoImporter:', '  externalObjects: {}', '  serializedVersion: 2', '  defaultReferences: []', '  executionOrder: 0', '  icon: {instanceID: 0}', '  userData: ', '  assetBundleName: ', '  assetBundleVariant: ')
    AssemblyDefinitionImporter          = @('AssemblyDefinitionImporter:') + $CommonImporterLines
    AssemblyDefinitionReferenceImporter = @('AssemblyDefinitionReferenceImporter:') + $CommonImporterLines
    PackageManifestImporter             = @('PackageManifestImporter:') + $CommonImporterLines
    TextScriptImporter                  = @('TextScriptImporter:') + $CommonImporterLines
    ShaderImporter                      = @('ShaderImporter:', '  externalObjects: {}', '  defaultTextures: []', '  nonModifiableTextures: []', '  userData: ', '  assetBundleName: ', '  assetBundleVariant: ')
}

$ImporterByExtension = @{
    '.cs'     = 'MonoImporter'
    '.asmdef' = 'AssemblyDefinitionImporter'
    '.asmref' = 'AssemblyDefinitionReferenceImporter'
    '.shader' = 'ShaderImporter'
    '.md'     = 'TextScriptImporter'
    '.txt'    = 'TextScriptImporter'
    '.json'   = 'TextScriptImporter'
    '.xml'    = 'TextScriptImporter'
    '.html'   = 'TextScriptImporter'
    '.htm'    = 'TextScriptImporter'
    '.bytes'  = 'TextScriptImporter'
    '.csv'    = 'TextScriptImporter'
    '.yaml'   = 'TextScriptImporter'
    '.fnt'    = 'TextScriptImporter'
}

function Test-UnityIgnoredName([string]$name) {
    return $name.StartsWith('.') -or $name.EndsWith('~') -or ($name -ieq 'cvs') -or
        $name.EndsWith('.tmp', [StringComparison]::OrdinalIgnoreCase)
}

function Get-RelativeName([string]$path) {
    return $path.Substring($Root.Length).TrimStart('\', '/').Replace('\', '/')
}

function Get-PackageScan([string]$root) {
    $assets = New-Object System.Collections.Generic.List[object]
    $metas = New-Object System.Collections.Generic.List[string]
    $pending = New-Object System.Collections.Generic.Stack[string]
    $pending.Push($root)
    while ($pending.Count -gt 0) {
        $folder = $pending.Pop()
        foreach ($item in @(Get-ChildItem -LiteralPath $folder -Force)) {
            $isFolder = [bool]$item.PSIsContainer
            if (-not $isFolder -and $item.Name.EndsWith($MetaSuffix, [StringComparison]::OrdinalIgnoreCase)) {
                $metas.Add($item.FullName)
                continue
            }
            if (Test-UnityIgnoredName $item.Name) { continue }
            $assets.Add([pscustomobject]@{ Path = $item.FullName; Name = $item.Name; Folder = $folder; IsFolder = $isFolder })
            if ($isFolder) { $pending.Push($item.FullName) }
        }
    }
    return [pscustomobject]@{
        Assets = @($assets | Sort-Object -Property Path -CaseSensitive)
        Metas  = @($metas | Sort-Object -CaseSensitive)
    }
}

function Get-ImporterName($asset) {
    if ($asset.IsFolder) { return 'Folder' }
    if ($asset.Name -ceq $PackageManifestName -and $asset.Folder -eq $Root) { return 'PackageManifestImporter' }
    $extension = [IO.Path]::GetExtension($asset.Name)
    if ($ImporterByExtension.ContainsKey($extension)) { return $ImporterByExtension[$extension] }
    return $null
}

function Read-MetaGuids([string[]]$metaPaths, $problems) {
    $pathsByGuid = @{}
    foreach ($metaPath in $metaPaths) {
        $text = [IO.File]::ReadAllText($metaPath, $Utf8NoBom)
        $match = $GuidPattern.Match($text)
        if (-not $match.Success) {
            $problems.Add("No valid GUID: $(Get-RelativeName $metaPath)")
            continue
        }
        $guid = $match.Groups[1].Value.ToLowerInvariant()
        if (-not $pathsByGuid.ContainsKey($guid)) { $pathsByGuid[$guid] = New-Object System.Collections.Generic.List[string] }
        $pathsByGuid[$guid].Add($metaPath)
    }
    foreach ($guid in @($pathsByGuid.Keys | Sort-Object)) {
        $owners = $pathsByGuid[$guid]
        if ($owners.Count -gt 1) {
            $problems.Add("Shared GUID ${guid}: $((@($owners) | ForEach-Object { Get-RelativeName $_ }) -join ', ')")
        }
    }
    return $pathsByGuid
}

function Test-FileExistsError($exception) {
    $current = $exception
    while ($null -ne $current) {
        if ($current -is [System.IO.IOException] -and $current.HResult -eq $FileExistsHResult) { return $true }
        $current = $current.InnerException
    }
    return $false
}

function New-MetaFile([string]$metaPath, [string]$importer, $usedGuids) {
    do { $guid = [guid]::NewGuid().ToString('N') } while ($usedGuids.ContainsKey($guid))
    $usedGuids[$guid] = $metaPath
    $text = ((@('fileFormatVersion: 2', "guid: $guid") + $ImporterLines[$importer]) -join "`n") + "`n"
    $bytes = $Utf8NoBom.GetBytes($text)
    try {
        $stream = [System.IO.File]::Open($metaPath, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::Write)
    }
    catch {
        if (Test-FileExistsError $_.Exception) { return $false }
        throw
    }
    try { $stream.Write($bytes, 0, $bytes.Length) }
    finally { $stream.Dispose() }
    return $true
}

$problems = New-Object System.Collections.Generic.List[string]
$scan = Get-PackageScan $Root
$metaSet = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
foreach ($metaPath in $scan.Metas) { [void]$metaSet.Add($metaPath) }
$assetSet = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
foreach ($asset in $scan.Assets) { [void]$assetSet.Add($asset.Path) }

foreach ($metaPath in $scan.Metas) {
    if (-not $assetSet.Contains($metaPath.Substring(0, $metaPath.Length - $MetaSuffix.Length))) {
        $problems.Add("Orphaned .meta: $(Get-RelativeName $metaPath)")
    }
}
$usedGuids = Read-MetaGuids $scan.Metas $problems

$missing = @($scan.Assets | Where-Object { -not $metaSet.Contains($_.Path + $MetaSuffix) })
$created = 0
foreach ($asset in $missing) {
    if ($Check) {
        $problems.Add("Missing .meta: $(Get-RelativeName $asset.Path)")
        continue
    }
    $importer = Get-ImporterName $asset
    if ($null -eq $importer) {
        $problems.Add("No importer is known for $(Get-RelativeName $asset.Path). Add one to this script, or let the Unity Editor write the .meta file.")
        continue
    }
    if (New-MetaFile ($asset.Path + $MetaSuffix) $importer $usedGuids) {
        $created++
        Write-Output "Created $(Get-RelativeName $asset.Path)$MetaSuffix ($importer)"
    }
}

Write-Output ("Checked {0} assets and {1} .meta files in {2}." -f $scan.Assets.Count, $scan.Metas.Count, $Root)
if (-not $Check) { Write-Output "Created $created .meta files." }
foreach ($problem in $problems) { Write-Output "PROBLEM $problem" }
if ($problems.Count -gt 0) {
    Write-Output "RESULT FAIL ($($problems.Count) problems)"
    exit 1
}
Write-Output 'RESULT PASS'
