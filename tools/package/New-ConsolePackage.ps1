<#
.SYNOPSIS
    Makes the console package of a NetRumble console release build for XBOX Series X|S with makepkg: the layout, the
    validation, the package and its manifest.

.DESCRIPTION
    The console package tool. It takes the output folder of the console release build method
    (NetRumble.Editor.Build.ConsoleReleaseBuild), which holds the build manifest release-build.json and the folder "player"
    with the loose layout "Loose" and the symbols "Symbols", and it runs these steps. A step runs only when every step
    before it passed.
    1. The input checks: the build manifest, the GDK edition of the build, the same commit for the build and for this
       repository, a clean working tree
       here, no change of the build's working tree other than the console overlay's (the rule of
       tools/console-overlay/ConsoleOverlay.ps1), the overlay disabled, the layout with its executable, game configuration
       and Game OS, the symbols, makepkg, a new or empty output folder, and a key file outside the repository and the folders
       of the package.
    2. The release check of tools/release-check with its console profile, on a new Editorless build of NetRumble's release
       profile: the code (checks a to c) and the console build (checks d and e). No development feature may be in the
       release build.
    3. makepkg genmap: the layout of the folder Loose, as Unity's console module makes it for a package.
    4. The layout filter: it removes each file group whose source folder must not ship. Then it lists every file of the
       layout, with its path in the package, in content-files.txt.
    5. The package file check of tools/release-check with its console profile.
    6. makepkg validate, with the same options as pack.
    7. makepkg pack for the console (no /pc), with the stable key (/lk) or makepkg's test key, the symbol folders that
       Unity's console module names, and the Submission Validator.
    8. The validator log: its result must be Success, with no failure. The tool prints the IDs of the warnings.
    9. The package manifest: each file of the content and of the package with its SHA-256, the commit, the version of the
       package, the tool versions and the validator's result.

    The tool never prints the path of the key file, and it writes no path into the package manifest.
    Exit codes: 0 = the package is made, and the validator says Success; 1 = a check or a makepkg step failed;
    2 = configuration or environment error.
    Works in Windows PowerShell 5.1 and PowerShell 7.

.PARAMETER BuildFolder
    The output folder of the console release build method: it holds release-build.json and the folder "player".

.PARAMETER OutputFolder
    A new or empty folder for the layout, the validator, the package and the package manifest. It must be outside the build
    folder. The package is in its folder "package".

.PARAMETER KeyFile
    The stable key, an LEKB file from "makepkg genkey", for a package that a devkit installs and Partner Center takes. Keep it
    outside the repository, the build folder and the output folder.

.PARAMETER TestKey
    Make a package with makepkg's test key, which every devkit knows, for a test on a devkit with "xbapp install". makepkg
    pack gets no key option then: the Package Encryption "Development" of Unity's console module. Its upload is not
    protected, so the GDK recommends a stable key for a package that you submit.

.PARAMETER MakePkg
    The path of makepkg.exe. The default is the bin folder of the GDK that the registry names, as Unity's GDK tools use.

.PARAMETER GdkEdition
    Package a build of another GDK edition than the validated one, on purpose: the edition that the build used
    (docs/console.md, "The GDK edition").

.PARAMETER UnityDataDir
    The Editor\Data folder of the Unity install for the Editorless build of the release check. The default is the Unity
    Hub folder of the project's Unity version.

.PARAMETER Validator
    A SubmissionValidator.dll on this PC to use, such as the newest one that an earlier package run downloaded. The tool then
    does not ask makepkg for a newer one (/updatesubval). Without it, the tool starts from the GDK's copy and asks makepkg for
    the newest one, as the PC package tool does.

.EXAMPLE
    powershell -File tools/package/New-ConsolePackage.ps1 -BuildFolder D:\nr\console-release-1 -OutputFolder D:\nr\console-package-1 -TestKey
#>
[CmdletBinding(DefaultParameterSetName = 'StableKey', PositionalBinding = $false)]
param(
    [Parameter(Mandatory = $true)]
    [string]$BuildFolder,

    [Parameter(Mandatory = $true)]
    [string]$OutputFolder,

    [Parameter(Mandatory = $true, ParameterSetName = 'StableKey')]
    [string]$KeyFile,

    [Parameter(Mandatory = $true, ParameterSetName = 'TestKey')]
    [switch]$TestKey,

    [string]$MakePkg = '',

    [string]$GdkEdition = '',

    [string]$UnityDataDir = '',

    [string]$Validator = ''
)

Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

# The constants and the steps that the PC and the console package tools share.
. (Join-Path $PSScriptRoot 'PackageSteps.ps1')
# The console overlay: the rule of the changes of a console build and the state of the overlay have one home there.
. (Join-Path $RepoRoot 'tools\console-overlay\ConsoleOverlay.ps1')

$BuildManifestName = 'release-build.json'
$BuildManifestKind = 'NetRumble console release build'
# The schema version of the build manifest (NetRumble.Editor.Build.ConsoleReleaseBuildManifest.SchemaVersion). Change both together.
$BuildManifestSchema = 4
$PackageManifestName = 'package-manifest.json'
$PackageManifestKind = 'NetRumble console package'
$PackageManifestSchema = 2
$PlayerProfile = 'console'
$GameConfigName = 'MicrosoftGame.config'

# makepkg packs the Game OS that the layout holds next to the executable (makepkg pack, option /gameos).
$GameOsName = 'GameOS.Xvd'

# Unity's console module keeps the symbols beside the layout, and names these folders to makepkg for the symbol bundle
# (PostProcessGameCorePlayer.CreatePackage in UnityEditor.GameCoreCommon.Extensions.dll of Unity 6000.3.24f1).
$SymbolFolderName = 'Symbols'
$SymbolSubfolders = @('Data\Native', 'Data\Plugins')

# The fields of the build manifest that the package manifest copies.
$CopiedBuildFields = @('unityVersion', 'gdkToolsVersion', 'gdkEdition', 'gdkEditionValidated', 'buildGuid', 'consoleBuildType', 'identityName', 'identityVersion', 'executable')

function Read-BuildManifest([string]$Path, [System.Collections.Generic.List[string]]$Problems) {
    try {
        $manifest = [System.IO.File]::ReadAllText($Path) | ConvertFrom-Json
    }
    catch {
        $Problems.Add("The build folder has no readable $BuildManifestName. Only a console release build that succeeded writes it.")
        return $null
    }

    $required = @('schemaVersion', 'kind', 'commit', 'workingTreeClean', 'workingTreeChanges', 'gitInfoExcludeHasEntries', 'gitInfoExcludeRead', 'resolvedPackages', 'gdkLibraries', 'playerFolder', 'layoutFolder') + $CopiedBuildFields
    foreach ($field in $required) {
        if ($null -eq $manifest.PSObject.Properties[$field]) {
            $Problems.Add("$BuildManifestName has no field $field.")
        }
    }
    if ($Problems.Count -gt 0) {
        return $null
    }
    if ($manifest.kind -ne $BuildManifestKind -or $manifest.schemaVersion -ne $BuildManifestSchema) {
        $Problems.Add("$BuildManifestName is not the manifest of a NetRumble console release build with schema version $BuildManifestSchema.")
        return $null
    }
    return $manifest
}

# A console build never has a clean working tree, because the console overlay changes shared files. Each change that the
# build manifest lists must be a change of the console overlay, by the rule of tools/console-overlay/ConsoleOverlay.ps1.
function Test-BuildChanges($Manifest, [System.Collections.Generic.List[string]]$Problems) {
    $definition = Read-ConsoleOverlay (Get-OverlayDefaultDefinition)
    $traceProblems = @(Get-ConsoleBuildTraceabilityProblems $definition $Manifest $RepoRoot $true)
    foreach ($problem in $traceProblems) { $Problems.Add($problem) }
}

# Checks what the steps need before any step runs. It adds each problem to the list, and it returns the build manifest.
# The messages never name the path of the key file.
function Test-Inputs($Paths, [System.Collections.Generic.List[string]]$Problems) {
    if (-not [System.IO.Directory]::Exists($Paths.Build)) {
        $Problems.Add('The build folder does not exist.')
        return $null
    }

    $manifest = Read-BuildManifest (Join-Path $Paths.Build $BuildManifestName) $Problems
    if ($null -eq $manifest) {
        return $null
    }

    $executable = "$($manifest.executable)"
    if (-not (Test-PlainName "$($manifest.playerFolder)") -or -not (Test-PlainName "$($manifest.layoutFolder)") -or -not (Test-PlainName $executable) -or
        -not $executable.EndsWith('.exe', [StringComparison]::OrdinalIgnoreCase)) {
        $Problems.Add("$BuildManifestName names a player folder, a layout folder or an executable that is not a plain name.")
        return $null
    }

    $player = Join-Path $Paths.Build $manifest.playerFolder
    $Paths.Content = Join-Path $player $manifest.layoutFolder
    $Paths.Symbols = Join-Path $player $SymbolFolderName
    foreach ($file in @($executable, $GameConfigName, $GameOsName)) {
        if (-not [System.IO.File]::Exists((Join-Path $Paths.Content $file))) {
            $Problems.Add("The layout folder $($manifest.layoutFolder) has no $file.")
        }
    }
    if (-not [System.IO.Directory]::Exists($Paths.Symbols)) {
        $Problems.Add("The player folder has no folder $SymbolFolderName, which holds the symbols of the package.")
    }

    if ($null -ne (Read-OverlayState $NetRumbleProject)) {
        $Problems.Add('The console overlay is enabled. Disable it first (tools/console-overlay/Disable-ConsoleOverlay.ps1): the release check builds the shared project.')
    }
    [void](Test-GdkEdition $manifest $GdkEdition $Problems)
    Test-RepositoryCommit "$($manifest.commit)" $Problems
    Test-BuildChanges $manifest $Problems

    Test-OutputFolder $Paths $Problems
    Test-KeyFile $Paths $Problems
    Test-PackageTools $Paths $Problems
    if ($Paths.Validator -ne '' -and ([System.IO.Path]::GetFileName($Paths.Validator) -ne $ValidatorDll -or -not [System.IO.File]::Exists($Paths.Validator))) {
        $Problems.Add("-Validator names no $ValidatorDll.")
    }
    return $manifest
}

# The symbol folders that Unity's console module names to makepkg, as one list that makepkg splits at semicolons. A folder
# that the build does not have stays out.
function Get-SymbolPaths([string]$Symbols) {
    $folders = @($Symbols) + @($SymbolSubfolders | ForEach-Object { Join-Path $Symbols $_ })
    return (@($folders | Where-Object { [System.IO.Directory]::Exists($_) }) -join ';')
}

function Write-PackageManifest($Paths, $BuildManifest, $ValidatorLog, $Removed, $ContentFiles, [string]$Encryption) {
    $copied = [ordered]@{}
    foreach ($field in $CopiedBuildFields) {
        $copied[$field] = $BuildManifest.$field
    }

    $packageFiles = foreach ($file in @(Get-ChildItem -LiteralPath $Paths.Package -File -ErrorAction SilentlyContinue | Sort-Object Name)) {
        Get-FileRecord $file.FullName $file.Name
    }
    $content = foreach ($file in $ContentFiles) {
        Get-FileRecord $file.Source $file.Path
    }
    $gameConfig = Join-Path $Paths.Content $GameConfigName

    $manifest = [ordered]@{
        schemaVersion = $PackageManifestSchema
        kind = $PackageManifestKind
        createdUtc = (Get-Date).ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", [System.Globalization.CultureInfo]::InvariantCulture)
        commit = $BuildManifest.commit
        packageVersion = Read-GameConfigVersion $gameConfig
        gameConfigSha256 = Get-Sha256 $gameConfig
        encryption = $Encryption
        makepkgVersion = Get-FileVersion $Paths.MakePkg
        validator = [ordered]@{
            log = $ValidatorLog.Log
            result = $ValidatorLog.Result
            failures = $ValidatorLog.Failures
            warnings = $ValidatorLog.Warnings
            warningIds = @($ValidatorLog.WarningIds)
            engineVersion = $ValidatorLog.EngineVersion
            dllVersion = Get-FileVersion (Join-Path $Paths.ValidatorFolder $ValidatorDll)
        }
        build = $copied
        removedFromLayout = @($Removed)
        contentFiles = @($content)
        packageFiles = @($packageFiles)
    }
    $json = ConvertTo-Json $manifest -Depth 6
    [System.IO.File]::WriteAllText((Join-Path $Paths.Output $PackageManifestName), $json + "`n", (New-Object System.Text.UTF8Encoding $false))
}

function Invoke-Package {
    $paths = [pscustomobject]@{
        Build = Resolve-CallerPath $BuildFolder
        Output = Resolve-CallerPath $OutputFolder
        Key = ''
        MakePkg = ''
        Validator = ''
        Content = ''
        Symbols = ''
        Layout = ''
        ValidatorFolder = ''
        Validate = ''
        Package = ''
    }
    if ($PSCmdlet.ParameterSetName -eq 'StableKey') {
        $paths.Key = Resolve-CallerPath $KeyFile
    }
    if ($MakePkg -ne '') {
        $paths.MakePkg = Resolve-CallerPath $MakePkg
    }
    else {
        $paths.MakePkg = Find-MakePkg
    }
    if ($Validator -ne '') {
        $paths.Validator = Resolve-CallerPath $Validator
    }

    Write-Step 'Input checks'
    $problems = New-Object System.Collections.Generic.List[string]
    $build = Test-Inputs $paths $problems
    if ($problems.Count -gt 0) {
        Write-Problems $problems
        return $ExitError
    }
    Write-Host "  The console build of commit $($build.commit), $($build.identityName) $($build.identityVersion), the $($build.consoleBuildType) Player, passes the input checks."

    $paths.Layout = Join-Path $paths.Output 'layout.xml'
    $paths.ValidatorFolder = Join-Path $paths.Output 'validator'
    $paths.Validate = Join-Path $paths.Output 'validate'
    $paths.Package = Join-Path $paths.Output 'package'
    foreach ($folder in @($paths.Output, $paths.ValidatorFolder, $paths.Validate, $paths.Package)) {
        [void][System.IO.Directory]::CreateDirectory($folder)
    }

    Write-Step 'Release check of the code and of the console build'
    $releaseExit = Invoke-ReleaseChecks $paths $PlayerProfile $UnityDataDir
    if ($releaseExit -ne $ExitPass) {
        Write-Host '  The release check did not pass, so nothing is packed.'
        return $releaseExit
    }

    Write-Step 'Layout'
    if ((Invoke-MakePkg $paths.MakePkg @('genmap', '/f', $paths.Layout, '/d', $paths.Content) '') -ne 0) {
        Write-Host '  makepkg genmap failed.'
        return $ExitCheckFailed
    }
    $removed = Remove-DoNotShipGroups $paths.Layout
    Write-Host "  The layout drops $($removed.Count) file groups that must not ship."
    $contentFiles = Get-LayoutFiles $paths.Layout $paths.Content $problems
    if ($problems.Count -gt 0) {
        Write-Problems $problems
        return $ExitCheckFailed
    }
    $list = [string[]]@($contentFiles | ForEach-Object { $_.Path })
    [System.IO.File]::WriteAllLines((Join-Path $paths.Output $ContentListName), $list, (New-Object System.Text.UTF8Encoding $false))
    Write-Host "  The layout maps $($list.Count) files. $ContentListName lists them."

    Write-Step 'Package file check'
    $checkExit = Invoke-ReleaseCheck @{ Command = 'files'; List = (Join-Path $paths.Output $ContentListName); Profile = $PlayerProfile }
    if ($checkExit -ne 0) {
        Write-Host '  The package file check did not pass, so nothing is packed.'
        return Get-FailureExit $checkExit
    }

    # makepkg loads the validator from a folder outside the content. Without -Validator, the GDK's copy is the fallback when
    # the download of the newest one fails, as in the PC package tool.
    $updateArguments = @()
    if ($paths.Validator -ne '') {
        Copy-Item -LiteralPath $paths.Validator -Destination $paths.ValidatorFolder
        Write-Host "  The validator is the one that -Validator names, version $(Get-FileVersion $paths.Validator). makepkg does not look for a newer one."
    }
    else {
        $installedValidator = Join-Path (Split-Path -Parent $paths.MakePkg) $ValidatorDll
        if ([System.IO.File]::Exists($installedValidator)) {
            Copy-Item -LiteralPath $installedValidator -Destination $paths.ValidatorFolder
        }
        $updateArguments = @('/updatesubval')
    }

    # makepkg pack encrypts a console package with a test key that every devkit knows when it gets no key option: the Package
    # Encryption "Development" of Unity's console module, which adds no option (PostProcessGameCorePlayer.CreatePackage).
    $keyArguments = @()
    $encryption = 'test key (no key option: Development)'
    if ($paths.Key -ne '') {
        $keyArguments = @('/lk', $paths.Key)
        $encryption = 'stable key (/lk)'
    }
    $sharedArguments = $keyArguments + @('/symbolpaths', (Get-SymbolPaths $paths.Symbols)) + $updateArguments + @('/validationpath', $paths.ValidatorFolder, '/validationcritical', '/loggable')

    Write-Step 'Validate'
    if ((Invoke-MakePkg $paths.MakePkg (@('validate', '/f', $paths.Layout, '/d', $paths.Content, '/pd', $paths.Validate) + $sharedArguments) $paths.Key) -ne 0) {
        Write-Host '  makepkg validate failed. Its log is in the folder "validate".'
        return $ExitCheckFailed
    }

    Write-Step 'Pack'
    $packExit = Invoke-MakePkg $paths.MakePkg (@('pack', '/f', $paths.Layout, '/d', $paths.Content, '/pd', $paths.Package) + $sharedArguments) $paths.Key

    Write-Step 'Validator log and package manifest'
    $validatorLog = Read-ValidatorLog $paths.Package @($paths.Content, $paths.Build, $paths.Output)
    Write-PackageManifest $paths $build $validatorLog $removed $contentFiles $encryption
    Write-Host "  Validator: $($validatorLog.Result), $($validatorLog.Failures) failures, $($validatorLog.Warnings) warnings, engine $($validatorLog.EngineVersion)."
    foreach ($text in $validatorLog.FailureTexts) {
        Write-Host "  failure: $text"
    }
    foreach ($id in $validatorLog.WarningIds) {
        Write-Host "  warning: $id"
    }
    Write-Host "  $PackageManifestName records the content, the package files and the result."

    if ($packExit -ne 0 -or $validatorLog.Result -ne 'Success' -or $validatorLog.Failures -ne 0) {
        Write-Host "  The package failed (makepkg pack exit code $packExit). Do not install or upload it."
        return $ExitCheckFailed
    }
    if ($paths.Key -eq '') {
        Write-Host '  The package passed. It has the test key of the devkits, for "xbapp install" on a devkit. Its upload is not protected.'
        return $ExitPass
    }
    Write-Host '  The package passed. The folder "package" holds the package and its EKB file.'
    return $ExitPass
}

try {
    exit (Invoke-Package)
}
catch {
    Write-Host "Tool error: $($_.Exception.GetType().Name): $($_.Exception.Message)"
    exit $ExitError
}
