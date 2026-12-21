# Writes tools/versions.json from the files that hold each version. With -Check, it changes nothing, and fails when
# the committed file is not the one that it would write.
#Requires -Version 7
[CmdletBinding()]
param(
    [switch]$Check
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'shared\SdkPin.ps1')

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$outputPath = 'tools/versions.json'
$schemaPath = Join-Path $PSScriptRoot 'versions.schema.json'
$projectVersionPath = 'ProjectSettings/ProjectVersion.txt'
$gameConfigPath = 'Assets/GameConfig/MicrosoftGameConfig.mgc'
$playFabSettingsPath = 'Assets/NetRumble/Adapters/PlayFab/Resources/NetRumble/PlayFabAdapterSettings.asset'
$unityRegistry = 'https://packages.unity.com'

$problems = [System.Collections.Generic.List[string]]::new()

function Read-RepoText([string]$Path) {
    $fullPath = Join-Path $root $Path
    if (-not (Test-Path -LiteralPath $fullPath -PathType Leaf)) {
        $problems.Add("$Path is missing.")
        return ''
    }
    return [IO.File]::ReadAllText($fullPath)
}

function Get-Match([string]$Text, [string]$Pattern, [string]$Path, [string]$What) {
    $match = [regex]::Match($Text, $Pattern, [Text.RegularExpressions.RegexOptions]::Multiline)
    if (-not $match.Success) {
        $problems.Add("$Path does not name $What.")
        return ''
    }
    return $match.Groups[1].Value
}

$unityVersion = Get-Match (Read-RepoText $projectVersionPath) '^m_EditorVersion:\s*(\S+)' `
    $projectVersionPath 'the Editor version'

$record = ConvertFrom-SdkPinJson (Read-RepoText $SdkRecordPath)
$sdk = Get-SdkRecord (Read-RepoText $SdkRecordPath)
if ($null -eq $sdk) {
    $problems.Add("$SdkRecordPath has no playFabSdk object with a hash, a sourceRepository and a sourceCommit.")
}
$floorText = "$(Get-SdkPinField $record 'minimumGdkEdition')"
if ($floorText -notmatch '^\d{6}$') {
    $problems.Add("$SdkRecordPath needs minimumGdkEdition as six digits, such as 260400.")
}

$sdkPackage = ConvertFrom-SdkPinJson (Read-RepoText "$SdkCopyPath/package.json")
$sdkVersion = "$(Get-SdkPinField $sdkPackage 'version')"
if ($sdkVersion -eq '') {
    $problems.Add("$SdkCopyPath/package.json has no version.")
}

$manifest = ConvertFrom-SdkPinJson (Read-RepoText 'Packages/manifest.json')
$dependencies = Get-SdkPinField $manifest 'dependencies'
$gdkPackages = @()
if ($null -ne $dependencies) {
    $gdkPackages = @($dependencies.PSObject.Properties | Where-Object { $_.Name -like 'com.unity.microsoft.gdk*' } |
        Sort-Object Name)
}
if ($gdkPackages.Count -eq 0) {
    $problems.Add('Packages/manifest.json names no com.unity.microsoft.gdk package.')
}

$gameConfig = Read-RepoText $gameConfigPath
$identity = Get-Match $gameConfig '<Identity\s[^>]*?\bName="([^"]+)"' $gameConfigPath 'the Identity Name'
$xboxTitle = Get-Match $gameConfig '<TitleId>([^<]+)</TitleId>' $gameConfigPath 'the TitleId'
$playFabTitle = Get-Match (Read-RepoText $playFabSettingsPath) '^\s*_titleId:\s*(\S+)' `
    $playFabSettingsPath 'the PlayFab title ID'

if ($problems.Count -gt 0) {
    Write-Host 'Versions: FAIL'
    $problems | ForEach-Object { Write-Host "- $_" }
    exit 1
}

$middleware = [System.Collections.Generic.List[object]]::new()
$middleware.Add([ordered]@{
        name    = 'PlayFabSDK_Unity'
        source  = $sdk.SourceRepository
        version = $sdkVersion
        commit  = $sdk.SourceCommit
        tree    = $sdk.Hash
    })
foreach ($package in $gdkPackages) {
    $middleware.Add([ordered]@{ name = $package.Name; source = $unityRegistry; version = [string]$package.Value })
}

$versions = [ordered]@{
    about         = "Written by tools/update-versions.ps1. Do not edit it. Change the file that holds the version, " +
        "then run pwsh tools/update-versions.ps1."
    schemaVersion = 1
    sample        = 'netrumble-unity'
    engine        = [ordered]@{ name = 'unity'; version = $unityVersion }
    gdk           = [ordered]@{ floor = [int]$floorText }
    middleware    = $middleware.ToArray()
    titles        = [ordered]@{ xbox = $xboxTitle; playfab = $playFabTitle; identity = $identity }
}
$json = (($versions | ConvertTo-Json -Depth 5) -replace "`r`n", "`n") + "`n"

$schemaErrors = $null
if (-not (Test-Json -Json $json -SchemaFile $schemaPath -ErrorVariable schemaErrors -ErrorAction SilentlyContinue)) {
    $problems.Add("The versions do not match tools/versions.schema.json: $($schemaErrors -join ' ')")
}

if ((Read-RepoText 'README.md') -notmatch "Unity $([regex]::Escape($unityVersion))\b") {
    $problems.Add("README.md does not name 'Unity $unityVersion', the version in $projectVersionPath.")
}

$outputFullPath = Join-Path $root $outputPath
if ($Check) {
    $committed = if (Test-Path -LiteralPath $outputFullPath) { [IO.File]::ReadAllText($outputFullPath) } else { '' }
    if (($committed -replace "`r`n", "`n") -cne $json) {
        $problems.Add("$outputPath is not up to date. Run pwsh tools/update-versions.ps1, and commit the file.")
    }
}

if ($problems.Count -gt 0) {
    Write-Host 'Versions: FAIL'
    $problems | ForEach-Object { Write-Host "- $_" }
    exit 1
}

if (-not $Check) {
    [IO.File]::WriteAllText($outputFullPath, $json, [Text.UTF8Encoding]::new($false))
    Write-Host "Wrote $outputPath."
}
Write-Host 'Versions: PASS'
exit 0
