<#
.SYNOPSIS
    Builds NetRumble's release check tool and runs one of its checks.

.DESCRIPTION
    1. Builds the ReleaseCheck tool with the .NET SDK (no NuGet packages).
    2. Runs one check with the rules of release-rules.json:
       - files: the package file check. Each file of a package's layout must be on the allow list, and no file may break a
         deny rule. The package tool runs it on the list of files that it writes, content-files.txt.
       - code: the release check of the code, checks (a) to (c). The development assemblies keep their define constraint,
         the release profile of the Editorless build skips them, and no release assembly holds a development type. With
         -Base, also the rule of the base: no type that was development code at the base reaches a release assembly from a
         file outside the development code.
       - build: the release check of a release build, checks (d) and (e). The build manifest names no development option,
         and the player's IL2CPP metadata holds no development name.
    files and build check the Windows player of a PC package, or with -Profile console the console player of a console
    package for XBOX Series X|S: its own allow list, its build manifest, the Build Type of Unity's console module and the
    game configuration of its layout. The deny rules and the development names are the same for both.

    tools/release-check/README.md explains the checks and their rules.
    Exit codes: 0 = the check passed; 1 = the check failed; 2 = configuration or environment error, or the tool did not build.
    Works in Windows PowerShell 5.1 and PowerShell 7.

.PARAMETER Command
    The check to run: files, code or build.

.PARAMETER List
    For files: the list of the files of a package's layout, one path in the package on each line.

.PARAMETER Editorless
    For code and build: the output folder of NetRumble's Editorless build, with its release profile gdk-player.

.PARAMETER BuildFolder
    For build: the output folder of the release build method, with release-build.json and the folder "player".

.PARAMETER Repo
    For code and build: the repository. The default is the repository of this script.

.PARAMETER Base
    For code: the base commit of the change, such as origin/main for a change that starts from it. The rule of the base reads the
    development code of that commit with Git. Without -Base, that rule does not run, and the report says so.

.PARAMETER Profile
    For files and build: the kind of release player. pc, the default, is the Windows player of a PC package; console is the
    console player of a console package for XBOX Series X|S.

.PARAMETER Rules
    The rules file. The default is release-rules.json next to this script.

.EXAMPLE
    pwsh -NoProfile -File tools/release-check/Invoke-ReleaseCheck.ps1 -Command code -Editorless out/unity-build

.EXAMPLE
    pwsh -NoProfile -File tools/release-check/Invoke-ReleaseCheck.ps1 -Command code -Editorless out/unity-build -Base 8ad5e07

.EXAMPLE
    pwsh -NoProfile -File tools/release-check/Invoke-ReleaseCheck.ps1 -Command build -Profile console -Editorless out/unity-build -BuildFolder D:\nr\console-release-1
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('files', 'code', 'build')]
    [string]$Command,

    [string]$List = '',

    [string]$Editorless = '',

    [string]$BuildFolder = '',

    [string]$Repo = '',

    [string]$Base = '',

    [ValidateSet('pc', 'console')]
    [string]$Profile = 'pc',

    [string]$Rules = ''
)

Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

$ExitConfigurationError = 2

# The script runs the tool from its own folder, so caller paths become full paths first.
function Resolve-CallerPath([string]$Path) {
    return $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
}

# The value of a parameter that the command needs, as a full path.
function Get-RequiredPath([string]$Value, [string]$Name) {
    if ($Value -eq '') {
        Write-Host "The check ""$Command"" needs -$Name."
        exit $ExitConfigurationError
    }
    return Resolve-CallerPath $Value
}

# Windows PowerShell 5.1 leaves $PSScriptRoot empty in parameter defaults, so the script resolves paths here.
$toolDir = $PSScriptRoot
if ($Rules -eq '') {
    $Rules = Join-Path $toolDir 'release-rules.json'
}
if ($Repo -eq '') {
    $Repo = Join-Path $toolDir '..\..'
}
$projectFile = Join-Path $toolDir 'ReleaseCheck\ReleaseCheck.csproj'
$toolAssembly = Join-Path $toolDir 'out\build\bin\ReleaseCheck\release\ReleaseCheck.dll'

$toolArguments = @($Command, '--rules', (Resolve-CallerPath $Rules))
if ($Base -ne '' -and $Command -ne 'code') {
    Write-Host "-Base is only for the check ""code""."
    exit $ExitConfigurationError
}
if ($Profile -ne 'pc' -and $Command -eq 'code') {
    Write-Host "-Profile is only for the checks ""files"" and ""build"". The check ""code"" reads the source, which a PC player and a console player share."
    exit $ExitConfigurationError
}
switch ($Command) {
    'files' {
        $toolArguments += @('--list', (Get-RequiredPath $List 'List'))
    }
    'code' {
        $toolArguments += @('--repo', (Resolve-CallerPath $Repo), '--editorless', (Get-RequiredPath $Editorless 'Editorless'))
        if ($Base -ne '') {
            $toolArguments += @('--base', $Base)
        }
    }
    'build' {
        $toolArguments += @('--repo', (Resolve-CallerPath $Repo), '--editorless', (Get-RequiredPath $Editorless 'Editorless'), '--build', (Get-RequiredPath $BuildFolder 'BuildFolder'))
    }
}
if ($Profile -ne 'pc') {
    $toolArguments += @('--profile', $Profile)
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
        Write-Host "The ReleaseCheck tool did not build (dotnet exit code $LASTEXITCODE)."
        exit $ExitConfigurationError
    }

    & dotnet $toolAssembly @toolArguments
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
