<#
.SYNOPSIS
    Runs every static check of NetRumble's build with one command.

.DESCRIPTION
    This script only puts the tools in order. Each tool keeps its own job and its own README:
    1. The platform defines: no C# file in Assets names UNITY_GAMECORE, the console module's define (docs/platform-defines.md).
    2. The development code: a C# file outside the development and Editor assemblies names DEVELOPMENT_BUILD only when
       tools/dev-code-allow-list.txt lists it, and each listed file still names it. The list names a partial class by its
       main file.
    3. The line length: no line of C# in Assets/NetRumble is longer than 120 characters, except a line that
       starts with an interpolated or verbatim string, and an #if or #elif line.
    4. The PlayFab SDK pin: the SDK comes from the copy in Packages/microsoft.playfab.sdk, whose Git tree ID at HEAD
       is the one that tools/release-dependencies.json records, and the folder has no change that no commit has. The
       manifest names no Git URL for the SDK. Then GDK Discovery: no copy in
       Packages/com.unity.microsoft.gdk.discovery overrides Discovery from the Unity registry. Then the GDK
       setup: tools/gdk-setup/Test-GdkSetup.ps1 checks that this PC builds with the GDK edition of the project. It only
       warns, so its result is WARN, never FAIL.
    5. tools/alloc-gate/analyzers/Get-UnityAnalyzers.ps1 gets Microsoft.Unity.Analyzers. It downloads the package once.
    6. tools/unity-build/Invoke-UnityBuild.ps1 compiles every profile of "all". The PlayFab adapter's assemblies compile with the
       analyzers and tools/alloc-gate/analyzers/unity-analyzers.globalconfig, so an analyzer warning fails the build.
    7. tools/release-check/Invoke-ReleaseCheck.ps1 -Command code: no development code reaches a release assembly of the
       Editorless build, and the development code at -Base is still development code.
    8. tools/alloc-gate/run-gate.ps1 runs the allocation gate on each player profile of "all" in tools/unity-build/profiles.json,
       except a profile with "packageSamples", which compiles the same adapter as another profile.
       The gate scans the PlayFab adapter's assemblies that the build compiled in that profile. The profile's assemblies.json
       names every assembly and PDB that the gate reads, and the gate checks the SHA-256 of each one before it scans.
    9. The EditMode tests: the Unity Editor runs NetRumble.Tests.EditMode in batch mode. The first run imports the
       project, so it takes several minutes. The step is skipped with -SkipEditModeTests, when no Editor is installed for
       ProjectVersion.txt, or when an open Editor holds the project's Temp\UnityLockfile. Then run the tests in the
       Test Runner. With -RequireEditModeTests, a missing or busy Editor is an error instead.
       An Editor that runs longer than -EditModeTimeoutMinutes is stopped, with its child processes.
    A step runs only when every step before it passed. The script ends with one summary.
    With -StaticOnly, the script stops after GDK Discovery. Those steps need only Git and PowerShell.

    Exit codes: 0 = every check passed; 1 = a check failed; 2 = configuration or environment error.
    Works in Windows PowerShell 5.1 and PowerShell 7.

.PARAMETER UnityDataDir
    The Editor\Data folder of the Unity install for the Editorless build and the EditMode tests. The default is the Unity
    Hub folder of the version in ProjectSettings\ProjectVersion.txt. The gate reads the class library that the build
    recorded from that install.

.PARAMETER AllowOtherEditorVersion
    Lets the Editorless build use the Editor of -UnityDataDir even when its version is not the one in
    ProjectSettings\ProjectVersion.txt. Use it to try the project on another Unity version. The EditMode tests use the
    same Editor, which upgrades the project in place, so it can change ProjectVersion.txt and other project files.

.PARAMETER Base
    The Git revision whose development code the release check compares with. The default is origin/main.

.PARAMETER StaticOnly
    Runs only the checks that need no Unity, .NET SDK or GDK: the platform defines, the development code, the line
    length, the PlayFab SDK pin and GDK Discovery.

.PARAMETER RequireEditModeTests
    Makes a missing Editor, or an Editor that holds the project, an error instead of a skipped step.

.PARAMETER EditModeTimeoutMinutes
    The longest time that the batch Editor may run the EditMode tests. The default is 60 minutes.
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [string]$UnityDataDir = '',
    [switch]$AllowOtherEditorVersion,
    [string]$Base = 'origin/main',
    [switch]$SkipEditModeTests,
    [switch]$StaticOnly,
    [switch]$RequireEditModeTests,
    [ValidateRange(1, 1440)]
    [int]$EditModeTimeoutMinutes = 60
)

Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

$ExitPass = 0
$ExitCheckFailed = 1
$ExitError = 2
$PlayerTarget = 'player'
$BuildResultName = 'assemblies.json'

$RepoRoot = Split-Path -Parent $PSScriptRoot
$DiscoveryPackageName = 'com.unity.microsoft.gdk.discovery'
$GdkSetupScript = Join-Path $PSScriptRoot 'gdk-setup\Test-GdkSetup.ps1'
$GdkSetupDetail = 'Warnings only. See docs/building.md#the-gdk-edition.'
$AnalyzerScript = Join-Path $RepoRoot 'tools\alloc-gate\analyzers\Get-UnityAnalyzers.ps1'
$AnalyzerConfig = Join-Path $RepoRoot 'tools\alloc-gate\analyzers\unity-analyzers.globalconfig'
$BuildScript = Join-Path $RepoRoot 'tools\unity-build\Invoke-UnityBuild.ps1'
$BuildProfiles = Join-Path $RepoRoot 'tools\unity-build\profiles.json'
$BuildOutDir = Join-Path $RepoRoot 'tools\unity-build\out\run'
$GateScript = Join-Path $RepoRoot 'tools\alloc-gate\run-gate.ps1'
$GateConfig = Join-Path $RepoRoot 'tools\alloc-gate\playfab-adapter.gate.json'
$GateReportRoot = Join-Path $RepoRoot 'tools\alloc-gate\out\report'
$ReleaseCheckScript = Join-Path $RepoRoot 'tools\release-check\Invoke-ReleaseCheck.ps1'
$HubEditorsRoot = 'C:\Program Files\Unity\Hub\Editor'
$UnityLockFile = Join-Path $RepoRoot 'Temp\UnityLockfile'
$TestOutDir = Join-Path $RepoRoot 'tools\unity-build\out\editmode-tests'
# Code tells a console from a PC at run time. Only the assembly definitions of the console assemblies name this define.
$ConsoleDefine = 'UNITY_GAMECORE'
$DevelopmentDefine = 'DEVELOPMENT_BUILD'
# The game files that may name DEVELOPMENT_BUILD. Each listed file must still name it.
$DevCodeAllowList = Join-Path $PSScriptRoot 'dev-code-allow-list.txt'
# The game's C# keeps each line short. A line that starts with an interpolated or verbatim string, after an optional
# operator, is exempt, because splitting that string makes garbage. An #if or #elif line is exempt, because C# cannot
# break a directive.
$LineLimit = 120
$LineLimitFolder = 'Assets\NetRumble'
$LineLimitExempt = '^\s*(#(if|elif)\b|([?:+]|=>)?\s*[$@]{1,2}")'

. (Join-Path $PSScriptRoot 'shared\SdkPin.ps1')

# Caller paths become full paths first, because the checks run with the working folder in the repository.
function Resolve-CallerPath([string]$Path) {
    return $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
}

if ($UnityDataDir -ne '') { $UnityDataDir = Resolve-CallerPath $UnityDataDir }

$Results = New-Object System.Collections.Generic.List[object]
$script:CheckNames = @()
$script:AnalyzerOutput = @()

function Add-Result([string]$Check, [string]$Status, [string]$Detail, [double]$Seconds) {
    $Results.Add([pscustomobject]@{ Check = $Check; Status = $Status; Detail = $Detail; Seconds = [int][Math]::Round($Seconds) })
}

# A setup step fails with any exit code but 0. A check fails with 1, and any other code means that it could not run.
function Get-Status([int]$ExitCode, [bool]$IsCheck) {
    if ($ExitCode -eq $ExitPass) { return 'pass' }
    if ($IsCheck -and $ExitCode -eq $ExitCheckFailed) { return 'FAIL' }
    return 'ERROR'
}

# Runs one tool script, shows its output, and returns its exit code. A script that throws counts as exit code 2.
function Invoke-Tool([string]$Title, [scriptblock]$Run) {
    Write-Host ''
    Write-Host "=== $Title" -ForegroundColor Cyan
    $global:LASTEXITCODE = 0
    try {
        # Write-Host keeps the tool's output out of this function's return value, and in order with the other lines.
        & $Run | ForEach-Object { Write-Host $_ }
        return [int]$LASTEXITCODE
    }
    catch {
        Write-Host "$Title stopped: $($_.Exception.Message)" -ForegroundColor Red
        return $ExitError
    }
}

# Fails when a C# file in Assets names the console module's define (docs/platform-defines.md).
function Test-PlatformDefines {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $RepoRoot 'Assets') -Recurse -File -Filter '*.cs' |
        Select-String -SimpleMatch -Pattern $ConsoleDefine)
    foreach ($hit in $hits) { Write-Host "$($hit.Path):$($hit.LineNumber): $($hit.Line.Trim())" }
    if ($hits.Count -gt 0) {
        Write-Host "$($hits.Count) line(s) name $ConsoleDefine. Use DevicePlatform.IsConsole, or move the code into a console assembly." -ForegroundColor Red
        $global:LASTEXITCODE = $ExitCheckFailed
        return
    }
    Write-Host "No C# file names $ConsoleDefine."
    $global:LASTEXITCODE = 0
}

# Fails when the PlayFab SDK does not come from the copy that tools/release-dependencies.json records.
function Test-SdkPin {
    $manifestText = Get-Content -LiteralPath (Join-Path $RepoRoot 'Packages\manifest.json') -Raw
    $recordText = Get-Content -LiteralPath (Join-Path $RepoRoot $SdkRecordPath) -Raw
    $tree = @(git -C $RepoRoot @(Get-SdkCopyTreeArguments 'HEAD'))
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Git cannot read $SdkCopyPath at HEAD." -ForegroundColor Red
        $global:LASTEXITCODE = $ExitError
        return
    }
    $changes = @(git -C $RepoRoot @(Get-SdkCopyStatusArguments))
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Git cannot read the state of $SdkCopyPath." -ForegroundColor Red
        $global:LASTEXITCODE = $ExitError
        return
    }
    $sdk = Get-SdkSource $manifestText $recordText (ConvertFrom-SdkCopyTreeLine ($tree -join "`n")) ($changes.Count -gt 0)
    if ($sdk.Problems.Count -gt 0) {
        foreach ($problem in $sdk.Problems) { Write-Host $problem -ForegroundColor Red }
        $global:LASTEXITCODE = $ExitCheckFailed
        return
    }
    Write-Host "The PlayFab SDK comes from the copy in $SdkCopyPath, Git tree $($sdk.Hash)."
    $global:LASTEXITCODE = 0
}

# Fails when a copy in Packages overrides Discovery from the Unity registry.
function Test-DiscoveryPackage {
    $copy = Join-Path $RepoRoot "Packages\$DiscoveryPackageName"
    if (Test-Path -LiteralPath $copy) {
        Write-Host "$copy overrides Discovery from the Unity registry. Move it out of Packages." -ForegroundColor Red
        $global:LASTEXITCODE = $ExitCheckFailed
        return
    }
    Write-Host 'GDK Discovery comes from the Unity registry.'
    $global:LASTEXITCODE = 0
}

# True for an assembly that no release player compiles: a development assembly, or an Editor assembly.
function Test-DevelopmentAssembly($Definition) {
    $constraints = @($Definition.PSObject.Properties['defineConstraints'] | ForEach-Object { $_.Value })
    $platforms = @($Definition.PSObject.Properties['includePlatforms'] | ForEach-Object { $_.Value })
    return ($constraints -contains 'UNITY_EDITOR || DEVELOPMENT_BUILD') -or ($platforms.Count -eq 1 -and $platforms[0] -eq 'Editor')
}

# Fails when a C# file outside the development and Editor assemblies names DEVELOPMENT_BUILD and the allow list does not
# list it, or when the list names a file that no longer does. The list names a partial class by its main file.
function Test-DevelopmentCode {
    $assets = Join-Path $RepoRoot 'Assets'
    $developmentFolders = @(Get-ChildItem -LiteralPath $assets -Recurse -File -Filter '*.asmdef' |
        Where-Object { Test-DevelopmentAssembly (Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json) } |
        ForEach-Object { $_.DirectoryName + [IO.Path]::DirectorySeparatorChar })
    $assemblyFolders = @(Get-ChildItem -LiteralPath $assets -Recurse -File -Filter '*.asmdef' |
        ForEach-Object { $_.DirectoryName + [IO.Path]::DirectorySeparatorChar } | Sort-Object Length -Descending)

    $found = New-Object 'System.Collections.Generic.SortedSet[string]' ([StringComparer]::Ordinal)
    foreach ($file in Get-ChildItem -LiteralPath $assets -Recurse -File -Filter '*.cs') {
        if (-not (Select-String -LiteralPath $file.FullName -SimpleMatch -Pattern $DevelopmentDefine -Quiet)) { continue }
        $owner = $assemblyFolders | Where-Object { $file.FullName.StartsWith($_, [StringComparison]::OrdinalIgnoreCase) } |
            Select-Object -First 1
        if ($null -ne $owner -and $developmentFolders -contains $owner) { continue }
        [void]$found.Add($file.FullName.Substring($RepoRoot.Length).TrimStart('\', '/').Replace('\', '/'))
    }

    $allowed = New-Object 'System.Collections.Generic.SortedSet[string]' ([StringComparer]::Ordinal)
    foreach ($line in Get-Content -LiteralPath $DevCodeAllowList) {
        $entry = $line.Trim()
        if ($entry -ne '' -and -not $entry.StartsWith('#')) { [void]$allowed.Add($entry) }
    }

    $added = @($found | Where-Object { -not $allowed.Contains($_) })
    $gone = @($allowed | Where-Object { -not $found.Contains($_) })
    foreach ($path in $added) { Write-Host "$path names $DevelopmentDefine. Move its development code into a development assembly." -ForegroundColor Red }
    foreach ($path in $gone) { Write-Host "$path no longer names $DevelopmentDefine. Remove it from $DevCodeAllowList." -ForegroundColor Red }
    if ($added.Count + $gone.Count -gt 0) {
        $global:LASTEXITCODE = $ExitCheckFailed
        return
    }
    Write-Host "$($found.Count) game file(s) name $DevelopmentDefine, and the allow list lists each of them."
    $global:LASTEXITCODE = 0
}

# Fails when a line of the game's C# is longer than $LineLimit characters and $LineLimitExempt does not match it.
function Test-LineLength {
    $count = 0
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $RepoRoot $LineLimitFolder) -Recurse -File -Filter '*.cs') {
        $lines = [IO.File]::ReadAllLines($file.FullName)
        for ($i = 0; $i -lt $lines.Length; $i++) {
            if ($lines[$i].Length -gt $LineLimit -and $lines[$i] -notmatch $LineLimitExempt) {
                Write-Host "$($file.FullName):$($i + 1): $($lines[$i].Trim())"
                $count++
            }
        }
    }
    if ($count -gt 0) {
        Write-Host ("$count line(s) are longer than $LineLimit characters. Break each one before an operator, " +
            "=> or an argument, and split a long plain string into literals joined with +.") -ForegroundColor Red
        $global:LASTEXITCODE = $ExitCheckFailed
        return
    }
    Write-Host "No line of the game's C# is longer than $LineLimit characters."
    $global:LASTEXITCODE = 0
}

# The Unity.exe of -UnityDataDir, or of the Unity Hub install of the project's version. Empty when it is missing.
function Get-UnityEditor {
    $dataDir = $UnityDataDir
    if ($dataDir -eq '') {
        $versionText = Get-Content -LiteralPath (Join-Path $RepoRoot 'ProjectSettings\ProjectVersion.txt') -Raw
        if ($versionText -notmatch '(?m)^m_EditorVersion:\s*(\S+)') { return '' }
        $dataDir = Join-Path $HubEditorsRoot "$($Matches[1])\Editor\Data"
    }
    $editor = Join-Path (Split-Path -Parent $dataDir) 'Unity.exe'
    if (Test-Path -LiteralPath $editor -PathType Leaf) { return $editor }
    return ''
}

# An open Editor holds Temp\UnityLockfile open. A file left by an Editor that crashed opens, so it does not count.
function Test-ProjectOpen {
    if (-not (Test-Path -LiteralPath $UnityLockFile -PathType Leaf)) { return $false }
    try {
        $stream = [IO.File]::Open($UnityLockFile, 'Open', 'ReadWrite', 'None')
        $stream.Dispose()
        return $false
    }
    catch [IO.IOException] {
        return $true
    }
}

# Runs the EditMode tests in a batch Editor and reads the NUnit results file. Fails when a test fails.
function Test-EditMode([string]$Editor) {
    [void](New-Item -ItemType Directory -Force -Path $TestOutDir)
    $resultsFile = Join-Path $TestOutDir 'results.xml'
    $logFile = Join-Path $TestOutDir 'editor.log'
    Remove-Item -LiteralPath $resultsFile -ErrorAction SilentlyContinue
    $arguments = @('-batchmode', '-nographics', '-projectPath', "`"$RepoRoot`"", '-runTests', '-testPlatform', 'EditMode',
        '-testResults', "`"$resultsFile`"", '-logFile', "`"$logFile`"")
    # Start-Process -Wait also waits for the Editor's compiler server, which outlives the Editor. So wait for Unity.exe only.
    # Reading Handle first keeps ExitCode readable after the wait.
    $process = Start-Process -FilePath $Editor -ArgumentList $arguments -PassThru -NoNewWindow
    [void]$process.Handle
    if (-not $process.WaitForExit($EditModeTimeoutMinutes * 60 * 1000)) {
        # A child process left running keeps the project locked and the license in use.
        & taskkill.exe /PID $process.Id /T /F 2>&1 | ForEach-Object { Write-Host $_ }
        [void]$process.WaitForExit(30000)
        $minutes = if ($EditModeTimeoutMinutes -eq 1) { '1 minute' } else { "$EditModeTimeoutMinutes minutes" }
        Write-Host "The Editor ran longer than $minutes and was stopped. See $logFile." -ForegroundColor Red
        $global:LASTEXITCODE = $ExitError
        return
    }
    if (-not (Test-Path -LiteralPath $resultsFile -PathType Leaf)) {
        Write-Host "The Editor wrote no results (exit code $($process.ExitCode)). See $logFile." -ForegroundColor Red
        $global:LASTEXITCODE = $ExitError
        return
    }
    $run = ([xml](Get-Content -LiteralPath $resultsFile -Raw)).'test-run'
    Write-Host "$($run.passed) passed, $($run.failed) failed, $($run.skipped) skipped of $($run.total). See $resultsFile."
    if ([int]$run.total -gt 0 -and [int]$run.failed -eq 0 -and $run.result -like 'Passed*') {
        $global:LASTEXITCODE = 0
        return
    }
    foreach ($case in $run.SelectNodes("//test-case[@result='Failed']")) {
        Write-Host "  FAIL $($case.fullname)" -ForegroundColor Red
    }
    $global:LASTEXITCODE = $ExitCheckFailed
}

# Marks each check that has no result yet as skipped.
function Skip-Rest {
    $done = @($Results | ForEach-Object Check)
    foreach ($check in $script:CheckNames) {
        if ($done -notcontains $check) { Add-Result $check 'skipped' 'An earlier step did not pass.' 0 }
    }
}

# A profile with "inAll": false compiles only when a command names it (tools/unity-build/README.md), so the gate skips it too.
function Test-InAll($Entry) {
    $flag = $Entry.PSObject.Properties['inAll']
    return ($null -eq $flag) -or [bool]$flag.Value
}

# A profile with "packageSamples" compiles the same PlayFab adapter as another profile, so the gate skips it.
function Test-CompilesSamples($Entry) {
    $samples = $Entry.PSObject.Properties['packageSamples']
    return ($null -ne $samples) -and @($samples.Value).Count -gt 0
}

function Write-Summary {
    Write-Host ''
    Write-Host "Build checks for $RepoRoot" -ForegroundColor Cyan
    foreach ($result in $Results) {
        Write-Host ('  {0,-8} {1,-36} {2,4} s  {3}' -f $result.Status, $result.Check, $result.Seconds, $result.Detail)
    }
    $code = $ExitPass
    if (@($Results | Where-Object Status -eq 'ERROR').Count -gt 0) { $code = $ExitError }
    elseif (@($Results | Where-Object Status -eq 'FAIL').Count -gt 0) { $code = $ExitCheckFailed }
    $word = @{ $ExitPass = 'pass'; $ExitCheckFailed = 'a check failed'; $ExitError = 'configuration or environment error' }[$code]
    Write-Host "Result: $word (exit code $code)"
    return $code
}

function Invoke-Checks {
    try {
        $profiles = Get-Content -LiteralPath $BuildProfiles -Raw | ConvertFrom-Json
        $playerProfiles = @($profiles.profiles | Where-Object { $_.target -eq $PlayerTarget -and (Test-InAll $_) -and -not (Test-CompilesSamples $_) } | ForEach-Object name)
    }
    catch {
        Write-Host "Cannot read $BuildProfiles : $($_.Exception.Message)" -ForegroundColor Red
        return $ExitError
    }
    $gateChecks = @($playerProfiles | ForEach-Object { "Allocation gate ($_)" })
    $staticChecks = @('Platform defines', 'Development code', 'Line length', 'PlayFab SDK pin', 'GDK Discovery')
    $script:CheckNames = $staticChecks
    if (-not $StaticOnly) {
        $script:CheckNames += @('GDK setup', 'Unity analyzers', 'Editorless build', 'Release check') + $gateChecks +
            @('EditMode tests')
    }
    if ($SkipEditModeTests -and $RequireEditModeTests) {
        Write-Host '-SkipEditModeTests and -RequireEditModeTests cannot be used together.' -ForegroundColor Red
        return $ExitError
    }

    # 1. The console module's define in C# files.
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $code = Invoke-Tool 'Platform defines' { Test-PlatformDefines }
    $status = Get-Status $code $true
    Add-Result 'Platform defines' $status (Join-Path $RepoRoot 'Assets') $watch.Elapsed.TotalSeconds
    if ($status -ne 'pass') { Skip-Rest; return Write-Summary }

    # 2. DEVELOPMENT_BUILD outside the development and Editor assemblies.
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $code = Invoke-Tool 'Development code' { Test-DevelopmentCode }
    $status = Get-Status $code $true
    Add-Result 'Development code' $status $DevCodeAllowList $watch.Elapsed.TotalSeconds
    if ($status -ne 'pass') { Skip-Rest; return Write-Summary }

    # 3. Lines longer than the limit in the game's C#.
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $code = Invoke-Tool 'Line length' { Test-LineLength }
    $status = Get-Status $code $true
    Add-Result 'Line length' $status (Join-Path $RepoRoot $LineLimitFolder) $watch.Elapsed.TotalSeconds
    if ($status -ne 'pass') { Skip-Rest; return Write-Summary }

    # 4. The PlayFab SDK pin, GDK Discovery and the GDK setup.
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $code = Invoke-Tool 'PlayFab SDK pin' { Test-SdkPin }
    $status = Get-Status $code $true
    Add-Result 'PlayFab SDK pin' $status (Join-Path $RepoRoot 'Packages\manifest.json') $watch.Elapsed.TotalSeconds
    if ($status -ne 'pass') { Skip-Rest; return Write-Summary }

    $watch = [Diagnostics.Stopwatch]::StartNew()
    $code = Invoke-Tool 'GDK Discovery' { Test-DiscoveryPackage }
    $status = Get-Status $code $true
    Add-Result 'GDK Discovery' $status (Join-Path $RepoRoot "Packages\$DiscoveryPackageName") $watch.Elapsed.TotalSeconds
    if ($status -ne 'pass') { Skip-Rest; return Write-Summary }
    if ($StaticOnly) { return Write-Summary }

    # The GDK setup only warns, so the next steps run whatever its result.
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $code = Invoke-Tool 'GDK setup' { & $GdkSetupScript -ProjectRoot $RepoRoot }
    $status = if ($code -eq $ExitPass) { 'pass' } else { 'WARN' }
    Add-Result 'GDK setup' $status $GdkSetupDetail $watch.Elapsed.TotalSeconds

    # 5. Microsoft.Unity.Analyzers. The script prints the path of the analyzer DLL.
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $code = Invoke-Tool 'Unity analyzers' { $script:AnalyzerOutput = @(& $AnalyzerScript) }
    $analyzerDll = if ($script:AnalyzerOutput.Count -gt 0) { [string]$script:AnalyzerOutput[-1] } else { '' }
    if ($code -eq $ExitPass -and $analyzerDll -eq '') { $code = $ExitError }
    $status = Get-Status $code $false
    Add-Result 'Unity analyzers' $status $(if ($status -eq 'pass') { $analyzerDll } else { $AnalyzerScript }) $watch.Elapsed.TotalSeconds
    if ($status -ne 'pass') { Skip-Rest; return Write-Summary }

    # 6. The Editorless build, with the analyzers on the PlayFab adapter's assemblies.
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $buildArguments = @{ ProjectRoot = $RepoRoot; OutputDir = $BuildOutDir; Analyzer = @($analyzerDll); AnalyzerConfig = @($AnalyzerConfig) }
    if ($UnityDataDir -ne '') { $buildArguments.UnityDataDir = $UnityDataDir }
    if ($AllowOtherEditorVersion) { $buildArguments.AllowOtherEditorVersion = $true }
    $code = Invoke-Tool 'Editorless build' { & $BuildScript @buildArguments }
    $status = Get-Status $code $true
    Add-Result 'Editorless build' $status (Join-Path $BuildOutDir 'report\build-report.md') $watch.Elapsed.TotalSeconds
    if ($status -ne 'pass') { Skip-Rest; return Write-Summary }

    # 7. The release check of the code that the Editorless build compiled.
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $code = Invoke-Tool 'Release check' { & $ReleaseCheckScript -Command code -Editorless $BuildOutDir -Base $Base }
    $status = Get-Status $code $true
    Add-Result 'Release check' $status "base $Base" $watch.Elapsed.TotalSeconds
    if ($status -ne 'pass') { Skip-Rest; return Write-Summary }
    # 8. The allocation gate on each player profile, with the inputs that tools/alloc-gate/README.md names. The build's
    #    assemblies.json of the profile names every assembly and PDB that the gate reads, and profiles.json gives the adapter's prefix.
    foreach ($profileName in $playerProfiles) {
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $gateOut = Join-Path $GateReportRoot $profileName
        $code = Invoke-Tool "Allocation gate ($profileName)" {
            $gateArguments = @{
                Config       = $GateConfig
                BuildResult  = Join-Path (Join-Path $BuildOutDir $profileName) $BuildResultName
                BuildProfile = $profileName
                ProfilesFile = $BuildProfiles
                SourceRoot   = $RepoRoot
                OutDir       = $gateOut
            }
            & $GateScript @gateArguments
        }
        Add-Result "Allocation gate ($profileName)" (Get-Status $code $true) (Join-Path $gateOut 'alloc-gate-report.md') $watch.Elapsed.TotalSeconds
    }
    if (@($Results | Where-Object { $_.Status -eq 'FAIL' -or $_.Status -eq 'ERROR' }).Count -gt 0) { Skip-Rest; return Write-Summary }

    # 9. The EditMode tests, in a batch Editor.
    if ($SkipEditModeTests) {
        Add-Result 'EditMode tests' 'skipped' 'The -SkipEditModeTests switch skips them. Run them in the Test Runner.' 0
        return Write-Summary
    }
    $editor = Get-UnityEditor
    $missingStatus = if ($RequireEditModeTests) { 'ERROR' } else { 'skipped' }
    if ($editor -eq '') {
        Add-Result 'EditMode tests' $missingStatus 'No Unity Editor for ProjectVersion.txt. Run the tests in the Test Runner.' 0
    }
    elseif (Test-ProjectOpen) {
        Add-Result 'EditMode tests' $missingStatus 'An open Editor holds the project. Run the tests in the Test Runner.' 0
    }
    else {
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $code = Invoke-Tool 'EditMode tests' { Test-EditMode $editor }
        Add-Result 'EditMode tests' (Get-Status $code $true) (Join-Path $TestOutDir 'results.xml') $watch.Elapsed.TotalSeconds
    }
    return Write-Summary
}

# dotnet looks for global.json from the working folder upward. The repository root holds the one global.json,
# so every tool runs with the working folder in the repository.
$exitCode = $ExitError
Push-Location -LiteralPath $RepoRoot
try {
    $exitCode = Invoke-Checks
}
catch {
    Write-Host "build.ps1 stopped: $($_.Exception.Message)" -ForegroundColor Red
}
finally {
    Pop-Location
}
exit $exitCode
