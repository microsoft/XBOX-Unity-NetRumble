<#
.SYNOPSIS
    Builds the static allocation gate and runs it on compiled assemblies.

.DESCRIPTION
    1. Builds AllocGate (Release) into out\bin. The build log goes to out\logs.
    2. Runs AllocGate with the given inputs. It writes alloc-gate-report.md and alloc-gate-report.json to -OutDir.

    The gate reads its files in one of two ways.
    - With -BuildResult, the assemblies.json of an Editorless build profile: the result names every assembly and PDB
      that the gate reads (the compiled PlayFab adapter DLLs and PDBs, the references of their compiles, and the class
      library), and the gate checks the SHA-256 of each one first. -BuildProfile names the profile that the result must
      describe. The gate takes the PlayFab adapter prefix from -ProfilesFile, which defaults to tools\unity-build\profiles.json.
      No other parameter may name an assembly or a reference file to read.
    - Without -BuildResult, the gate configuration names the assemblies to scan. Give them with -AssemblyDir (the folder
      that holds them and their portable PDBs) or -AssemblyList (a text file with one DLL path per line). Give the compile
      references with -ReferenceList (text files with one path per line), -ReferenceRsp (compiler response files; the gate
      reads their -r: options) and -ReferenceDir (folders), and the IL2CPP class library with -ClassLibraryDir.

    Exit codes: 0 = the gate passes; 1 = the gate fails (failing findings, stale allow-list rules, or the PlayFab adapter
    assemblies that did not build); 2 = the gate could not run (bad input, a build result that does not match the files
    that it names, or a build failure).
    Works in Windows PowerShell 5.1 and PowerShell 7.
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter(Mandatory = $true)][string]$Config,
    [string]$AssemblyDir = '',
    [string]$AssemblyList = '',
    [string]$BuildResult = '',
    [string]$BuildProfile = '',
    [string]$ProfilesFile = '',
    [string[]]$ReferenceList = @(),
    [string[]]$ReferenceRsp = @(),
    [string[]]$ReferenceDir = @(),
    [string]$ClassLibraryDir = '',
    [string]$SourceRoot = '',
    [string]$OutDir = ''
)

Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

$ExitError = 2
$GateRoot = $PSScriptRoot
if ($SourceRoot -eq '') { $SourceRoot = [IO.Path]::GetFullPath((Join-Path $GateRoot '..\..')) }
if ($OutDir -eq '') { $OutDir = Join-Path (Join-Path $GateRoot 'out') 'report' }
if ($BuildResult -ne '' -and $ProfilesFile -eq '') { $ProfilesFile = [IO.Path]::GetFullPath((Join-Path $GateRoot '..\unity-build\profiles.json')) }

# The script changes to its own folder, inside the repository, so dotnet finds the repository's global.json.
# So caller paths become full paths first.
function Resolve-CallerPath([string]$Path) {
    if ($Path -eq '') { return '' }
    return $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
}

$Config = Resolve-CallerPath $Config
$AssemblyDir = Resolve-CallerPath $AssemblyDir
$AssemblyList = Resolve-CallerPath $AssemblyList
$BuildResult = Resolve-CallerPath $BuildResult
$ProfilesFile = Resolve-CallerPath $ProfilesFile
$ReferenceList = @($ReferenceList | ForEach-Object { Resolve-CallerPath $_ })
$ReferenceRsp = @($ReferenceRsp | ForEach-Object { Resolve-CallerPath $_ })
$ReferenceDir = @($ReferenceDir | ForEach-Object { Resolve-CallerPath $_ })
$ClassLibraryDir = Resolve-CallerPath $ClassLibraryDir
$SourceRoot = Resolve-CallerPath $SourceRoot
$OutDir = Resolve-CallerPath $OutDir

function Initialize-DotnetEnvironment {
    $env:DOTNET_NOLOGO = '1'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
}

function Build-Gate {
    $logDir = Join-Path (Join-Path $GateRoot 'out') 'logs'
    New-Item -ItemType Directory -Force -Path $logDir | Out-Null
    $log = Join-Path $logDir 'AllocGate-Release.log'
    $project = Join-Path (Join-Path $GateRoot 'AllocGate') 'AllocGate.csproj'
    & dotnet build $project -c Release -nologo -tl:off -v:quiet "-flp:LogFile=$log;Verbosity=normal;Encoding=UTF-8" | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet build AllocGate failed with exit code $LASTEXITCODE. See $log"
    }
    return Join-Path (Join-Path (Join-Path (Join-Path (Join-Path $GateRoot 'out') 'bin') 'AllocGate') 'release') 'AllocGate.dll'
}

function Get-GateArguments {
    $arguments = @('--config', $Config, '--source-root', $SourceRoot, '--out', $OutDir)
    if ($ClassLibraryDir -ne '') { $arguments += @('--class-library', $ClassLibraryDir) }
    if ($AssemblyDir -ne '') { $arguments += @('--assembly-dir', $AssemblyDir) }
    if ($AssemblyList -ne '') { $arguments += @('--assembly-list', $AssemblyList) }
    if ($BuildResult -ne '') { $arguments += @('--build-result', $BuildResult) }
    if ($BuildProfile -ne '') { $arguments += @('--build-profile', $BuildProfile) }
    if ($ProfilesFile -ne '') { $arguments += @('--profiles-file', $ProfilesFile) }
    foreach ($list in $ReferenceList) { $arguments += @('--reference-list', $list) }
    foreach ($rsp in $ReferenceRsp) { $arguments += @('--reference-rsp', $rsp) }
    foreach ($folder in $ReferenceDir) { $arguments += @('--reference-dir', $folder) }
    return , $arguments
}

Push-Location $GateRoot
try {
    Initialize-DotnetEnvironment
    $gate = Build-Gate
    $arguments = Get-GateArguments
    & dotnet $gate @arguments | Out-Host
    $exitCode = $LASTEXITCODE
}
catch {
    Write-Host "run-gate.ps1 FAILED: $($_.Exception.Message)" -ForegroundColor Red
    $exitCode = $ExitError
}
finally {
    Pop-Location
}
exit $exitCode
