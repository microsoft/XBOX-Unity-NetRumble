<#
.SYNOPSIS
    Compiles a Unity project's script assemblies outside the Unity Editor (the "Editorless build").

.DESCRIPTION
    1. Builds the UnityBuild tool with the .NET SDK (no NuGet packages).
    2. Runs it on the Unity project: it resolves the packages of Packages/manifest.json, reads every assembly
       definition, and compiles the selected profiles of profiles.json with the Roslyn compiler that ships with Unity.
    3. Writes build-report.md and build-report.json under the output folder.

    This is a static check, not a Unity build. See tools/unity-build/README.md.
    Exit codes: 0 = every profile passed; 1 = a profile failed; 2 = configuration or environment error, or the tool did not build.
    Works in Windows PowerShell 5.1 and PowerShell 7.

.PARAMETER ProjectRoot
    The Unity project root. The default is the repository root, two folders above this script.

.PARAMETER BuildProfile
    One profile name from profiles.json, or "all" (the default): every profile except those with "inAll": false.

.PARAMETER OutputDir
    The folder for compiler output and reports. The default is tools/unity-build/out/run.
    The tool uses only an empty folder or a folder that it made before.

.PARAMETER UnityDataDir
    The Editor\Data folder of the Unity install. The default is the Unity Hub folder of the project's Unity version.

.PARAMETER AllowOtherEditorVersion
    Builds with the Editor of -UnityDataDir even when its version is not the one in ProjectSettings\ProjectVersion.txt.
    Use it to try the project on another Unity version. Without it, a different version is a configuration error.

.PARAMETER Analyzer
    Roslyn analyzer DLLs. Only the PlayFab adapter assemblies compile with them, and their warnings fail the profile.
    tools/build.ps1 passes Microsoft.Unity.Analyzers here.

.PARAMETER AnalyzerConfig
    Global analyzer configuration files for the same assemblies, for example one that raises the analyzers' diagnostics to warnings.
#>
[CmdletBinding()]
param(
    [string]$ProjectRoot = '',
    [string]$BuildProfile = 'all',
    [string]$OutputDir = '',
    [string]$UnityDataDir = '',
    [switch]$AllowOtherEditorVersion,
    [string[]]$Analyzer = @(),
    [string[]]$AnalyzerConfig = @()
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$ExitConfigurationError = 2

# The script runs the tool from its own folder, so caller paths become full paths first.
function Resolve-CallerPath([string]$Path) {
    return $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
}

# Windows PowerShell 5.1 leaves $PSScriptRoot empty in parameter defaults, so the script resolves paths here.
$toolDir = $PSScriptRoot
if ($ProjectRoot -eq '') {
    $ProjectRoot = [System.IO.Path]::GetFullPath((Join-Path $toolDir '..\..'))
}
if ($OutputDir -eq '') {
    $OutputDir = Join-Path $toolDir 'out\run'
}
$ProjectRoot = Resolve-CallerPath $ProjectRoot
$OutputDir = Resolve-CallerPath $OutputDir
$cacheDir = Join-Path $toolDir 'out\cache'
$projectFile = Join-Path $toolDir 'UnityBuild\UnityBuild.csproj'
$toolAssembly = Join-Path $toolDir 'out\build\bin\UnityBuild\release\UnityBuild.dll'
$profilesFile = Join-Path $toolDir 'profiles.json'

$toolArguments = @('--project', $ProjectRoot, '--profiles', $profilesFile, '--out', $OutputDir, '--cache', $cacheDir, '--profile', $BuildProfile)
if ($UnityDataDir -ne '') {
    $toolArguments += @('--unity-data', (Resolve-CallerPath $UnityDataDir))
}
if ($AllowOtherEditorVersion) {
    $toolArguments += '--allow-other-editor-version'
}
foreach ($path in $Analyzer) {
    $toolArguments += @('--analyzer', (Resolve-CallerPath $path))
}
foreach ($path in $AnalyzerConfig) {
    $toolArguments += @('--analyzer-config', (Resolve-CallerPath $path))
}

# The .NET SDK looks for global.json from the working folder upward. The script runs dotnet from the tool folder,
# inside the repository, so the repository's global.json applies.
Push-Location $toolDir
try {
    # Windows PowerShell 5.1 turns native stderr into terminating errors when ErrorActionPreference is Stop.
    $ErrorActionPreference = 'Continue'
    $buildOutput = & dotnet build $projectFile -c Release --nologo -v:quiet 2>&1 | ForEach-Object { "$_" }
    if ($LASTEXITCODE -ne 0) {
        $buildOutput | Write-Host
        Write-Host "The UnityBuild tool did not build (dotnet exit code $LASTEXITCODE)."
        exit $ExitConfigurationError
    }

    & dotnet $toolAssembly @toolArguments
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
