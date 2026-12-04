<#
.SYNOPSIS
    Checks that this PC builds NetRumble with the GDK edition that the project is validated with. It only warns.

.DESCRIPTION
    Assets/Plugins/GDK/GdkEdition.json names the GDK edition of the project. Unity's GDK package and the PlayFab SDK
    copy their PC libraries from that edition into Assets/Plugins/GDK. The script changes nothing. It checks:
    1. GdkEdition.json names the edition of the commit at HEAD, or the edition of -GdkEdition. The PlayFab SDK rewrites
       the file when its edition is not installed.
    2. That edition is installed with its PC parts (the GRDK).
    3. No installed edition lacks the GRDK. GDK Discovery 1.3.0 throws a null reference with such an edition.
    4. Each library that the PlayFab SDK needs is in Assets/Plugins/GDK, and is the library of that edition. The SDK
       copies a library only when it is missing, and only when the Editor runs (not in batch mode with -quit). So a
       change of edition can leave the libraries of the old edition. The script reads the names of the libraries from
       the SDK copy in Packages/microsoft.playfab.sdk (GdkConstants.cs).
    With -Console, or when Assets/Plugins/ConsoleGDK exists, it also checks the console edition:
    5. The console edition is installed with its XBOX extensions (the GXDK).
    6. Each library that the PlayFab SDK needs is in Assets/Plugins/ConsoleGDK, and is the library of the console
       edition.
    7. With -Console only: GameDKCoreLatest names the console edition. The console shader compiler loads its compiler
       from that folder.
    Each warning says how to fix it.

    Exit codes: 0 = no warning; 1 = a warning; 2 = the script could not run.
    Works in Windows PowerShell 5.1 and PowerShell 7.

.PARAMETER ProjectRoot
    The Unity project. The default is the root of this repository.

.PARAMETER GdkEdition
    The edition that you build with on purpose. The default is the edition of GdkEdition.json in the commit at HEAD.

.PARAMETER Console
    Also check the console edition, and GameDKCoreLatest.

.PARAMETER ConsoleEdition
    The console edition. The default is the edition of the console module's override file in ProjectSettings, or else
    the edition that the console modules ask for (moduleEdition in tools/console-overlay/netrumble-console-overlay.json).
#>
[CmdletBinding()]
param(
    [string]$ProjectRoot = '',
    [string]$GdkEdition = '',
    [switch]$Console,
    [string]$ConsoleEdition = ''
)

Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot '..\shared\GdkEditions.ps1')

$ExitPass = 0
$ExitWarning = 1
$ExitError = 2
$TrackerRelative = 'Assets/Plugins/GDK/GdkEdition.json'
$PcPluginsRelative = 'Assets\Plugins\GDK'
$ConsolePluginsRelative = 'Assets\Plugins\ConsoleGDK'
$OverlayDefinition = Join-Path $PSScriptRoot '..\console-overlay\netrumble-console-overlay.json'
$EditionPattern = '^[0-9]{6}$'
$BuildingDoc = 'docs/building.md#the-gdk-edition'
$NoGrdkKeyDoc = 'docs/building.md#gdk-editions-without-a-grdk-registry-key'

$SdkPackage = 'microsoft.playfab.sdk'
$SdkConstantsRelative = 'PlayFabTools\GdkConstants.cs'

# The libraries that the PlayFab SDK copies, from the SDK that Unity resolved (Get-SdkLibraries).
$PcLibraries = @()
$ConsoleLibraries = @()

$Warnings = New-Object System.Collections.Generic.List[object]

function Add-Warning([string]$Text, [string[]]$Fix) {
    $Warnings.Add([pscustomobject]@{ Text = $Text; Fix = $Fix })
}

function Read-TrackedEdition([string]$Json) {
    $value = [string]($Json | ConvertFrom-Json).GdkEdition
    if ($value -notmatch $EditionPattern) { return '' }
    return $value
}

function Read-CommittedTracker {
    # Windows PowerShell turns the stderr of a native command into an error, which 'Stop' would throw.
    $ErrorActionPreference = 'Continue'
    $text = git -C $root show "HEAD:$TrackerRelative" 2>$null
    if ($LASTEXITCODE -ne 0) { return $null }
    return ($text -join "`n")
}

# The folder of the PlayFab SDK copy in Packages. $null when the copy has no GdkConstants.cs.
function Get-SdkFolder {
    $copy = Join-Path $root "Packages\$SdkPackage"
    if (Test-Path -LiteralPath (Join-Path $copy $SdkConstantsRelative) -PathType Leaf) { return $copy }
    return $null
}

# The names in the array $Field of the SDK's GdkConstants.cs. The source holds both arrays, whatever the build target.
function Read-SdkLibraries([string]$SdkFolder, [string]$Field) {
    $text = [System.IO.File]::ReadAllText((Join-Path $SdkFolder $SdkConstantsRelative))
    $match = [regex]::Match($text,
        "\b$Field(?:\s*\{\s*get;\s*\})?\s*=\s*(?:(?:System\.)?Array\.AsReadOnly\(\s*)?new\s+string\[\]\s*\{(?<names>[^}]*)\}")
    if (-not $match.Success) {
        throw ("The PlayFab SDK's $SdkConstantsRelative has no $Field, so the script cannot list the libraries. " +
            'Update tools/gdk-setup/Test-GdkSetup.ps1 for this SDK.')
    }
    return @([regex]::Matches($match.Groups['names'].Value, '"([^"]+)"') | ForEach-Object { $_.Groups[1].Value })
}

# Reads the libraries that the PlayFab SDK copies. Without the SDK copy, the script checks no missing library.
function Get-SdkLibraries {
    $sdk = Get-SdkFolder
    if ($null -eq $sdk) {
        Add-Warning ("The PlayFab SDK copy in Packages\$SdkPackage has no $SdkConstantsRelative, so the script " +
            'cannot tell which libraries the SDK needs.') @(
            "Run 'git status' in the repository, and give back the files of Packages\$SdkPackage from Git.",
            'Run this script again.')
        return
    }
    $script:PcLibraries = Read-SdkLibraries $sdk 'RequiredGdkBinaries'
    $script:ConsoleLibraries = Read-SdkLibraries $sdk 'RequiredGdkConsoleBinaries'
}

function Get-InstalledList([object[]]$Editions, [string]$Property) {
    $names = @($Editions | Where-Object { $_.$Property } | ForEach-Object Edition)
    if ($names.Count -eq 0) { return 'none' }
    return $names -join ', '
}

# The libraries in $Folder that differ from the file of the same name in $SourceFolder.
function Get-StaleLibraries([string]$Folder, [string]$SourceFolder) {
    $stale = New-Object System.Collections.Generic.List[string]
    if (-not (Test-Path -LiteralPath $Folder -PathType Container)) { return @() }
    foreach ($library in @(Get-ChildItem -LiteralPath $Folder -File -Filter '*.dll')) {
        $source = Join-Path $SourceFolder $library.Name
        if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { continue }
        if ((Get-FileHash -LiteralPath $library.FullName).Hash -ne (Get-FileHash -LiteralPath $source).Hash) {
            $stale.Add($library.Name)
        }
    }
    return $stale.ToArray()
}

function Test-Libraries([string]$Relative, $Edition, [string]$SourceRelative, [string[]]$Required, [string]$Reopen) {
    $folder = Join-Path $root $Relative
    $missing = @($Required | Where-Object { -not (Test-Path -LiteralPath (Join-Path $folder $_) -PathType Leaf) })
    if ($missing.Count -gt 0) {
        Add-Warning ("$($missing.Count) library file(s) are missing from ${Relative}: $($missing -join ', '). The " +
            'PlayFab SDK copies them when the Unity Editor opens the project, but not in batch mode with -quit.') @(
            $Reopen,
            'Wait until the Editor finishes its import, then close it.')
    }
    $stale = @(Get-StaleLibraries $folder (Join-Path $Edition.Folder $SourceRelative))
    if ($stale.Count -eq 0) { return }
    Add-Warning ("$($stale.Count) library file(s) in $Relative are not the files of GDK edition $($Edition.Edition): " +
        "$($stale -join ', '). They come from another edition, because the PlayFab SDK copies a library only " +
        'when it is missing.') @(
        'Close the Unity Editor.',
        "Delete these .dll files from $Relative. Keep GdkEdition.json.",
        $Reopen,
        'Wait until the Editor finishes its import, then close it.')
}

function Get-DefaultConsoleEdition {
    $definition = Get-Content -LiteralPath $OverlayDefinition -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($file in @($definition.gdkEditionOverride.files)) {
        $path = Join-Path $root ([string]$file).Replace('/', '\')
        if (Test-Path -LiteralPath $path -PathType Leaf) {
            return ([System.IO.File]::ReadAllText($path)).Trim()
        }
    }
    return [string]$definition.gdkEditionOverride.moduleEdition
}

function Test-PcEdition([object[]]$Editions) {
    $source = '-GdkEdition'
    if ($GdkEdition -eq '') {
        $committed = Read-CommittedTracker
        if ($null -eq $committed) {
            throw "The commit at HEAD holds no $TrackerRelative. Run the script in a clone of NetRumble, or pass -GdkEdition."
        }
        $script:GdkEdition = Read-TrackedEdition $committed
        $source = 'the commit at HEAD'
    }
    Write-Host "  Validated edition: $GdkEdition ($source)"

    $tracked = ''
    $trackerPath = Join-Path $root $TrackerRelative.Replace('/', '\')
    if (Test-Path -LiteralPath $trackerPath -PathType Leaf) {
        $tracked = Read-TrackedEdition ([System.IO.File]::ReadAllText($trackerPath))
    }
    Write-Host "  Tracked edition:   $(if ($tracked -ne '') { $tracked } else { 'none' }) ($TrackerRelative)"
    if ($tracked -ne $GdkEdition) {
        $validated = Get-GdkEdition $Editions $GdkEdition
        $fix = @(
            "Close the Unity Editor, and run: git restore $TrackerRelative",
            'Run this script again: it lists the library files to delete.',
            "To build with another edition on purpose, keep the change, do not commit it, and see $BuildingDoc.")
        if ($null -eq $validated -or -not $validated.HasGrdk) {
            $fix = @("Install GDK edition $GdkEdition with its PC parts ($GdkReleasesUrl).") + $fix
        }
        Add-Warning ("$TrackerRelative names GDK edition '$tracked', not $GdkEdition. The PlayFab SDK changes the file " +
            'when its edition is not installed, and the libraries then come from another edition.') $fix
    }

    $edition = Get-GdkEdition $Editions $tracked
    if ($tracked -ne '' -and ($null -eq $edition -or -not $edition.HasGrdk)) {
        Add-Warning ("GDK edition $tracked is not installed with its PC parts. Unity's GDK package copies no library " +
            "then, and the PlayFab SDK switches the project to another edition. Installed: " +
            "$(Get-InstalledList $Editions 'HasGrdk').") @(
            "Install GDK edition $tracked with its PC parts ($GdkReleasesUrl).",
            'Open the project again.')
    }
    elseif ($null -ne $edition) {
        Test-Libraries $PcPluginsRelative $edition 'windows\bin\x64' $PcLibraries ('Open the project in the Unity ' +
            "Editor. Unity's GDK package and the PlayFab SDK copy the libraries of edition $tracked.")
    }

    foreach ($noGrdk in @($Editions | Where-Object NoGrdkKey)) {
        Add-Warning ("GDK edition $($noGrdk.Edition) has no GRDK registry key. GDK Discovery 1.3.0 then " +
            "throws a null reference. The PlayFab SDK finds no GDK, and Unity's console module says that the console " +
            'edition is not installed.') @(
            ("Opt into the legacy layout when reinstalling GDK edition $($noGrdk.Edition). This adds the GRDK key. " +
                'Microsoft removes that option in April 2027.'),
            ("Or uninstall GDK edition $($noGrdk.Edition). Adding the XBOX extensions without the legacy layout " +
                "does not add the GRDK key ($NoGrdkKeyDoc)."))
    }
}

function Test-ConsoleEdition([object[]]$Editions) {
    if ($ConsoleEdition -eq '') { $script:ConsoleEdition = Get-DefaultConsoleEdition }
    Write-Host "  Console edition:   $ConsoleEdition"
    $edition = Get-GdkEdition $Editions $ConsoleEdition
    if ($null -eq $edition -or -not $edition.HasGxdk) {
        Add-Warning ("GDK edition $ConsoleEdition is not installed with its XBOX extensions (the GXDK). The console " +
            "build finds no GDK. Installed with the GXDK: $(Get-InstalledList $Editions 'HasGxdk').") @(
            "Install GDK edition $ConsoleEdition with its XBOX extensions.",
            'Or enable the console overlay with -GdkEdition and an installed edition (docs/console.md#the-gdk-edition).')
        return
    }
    Test-Libraries $ConsolePluginsRelative $edition 'xbox\bin\x64' $ConsoleLibraries ('Open the project in the Unity ' +
        "Editor with a console build target active. The PlayFab SDK copies the libraries of edition $ConsoleEdition.")

    if (-not $Console) { return }
    $latest = [string][Environment]::GetEnvironmentVariable('GameDKCoreLatest')
    $folder = $edition.Folder.TrimEnd('\')
    if ($latest.TrimEnd('\') -ne $folder) {
        $missing = if ($latest -ne '' -and -not (Test-Path -LiteralPath $latest -PathType Container)) {
            ' That folder does not exist.'
        }
        else { '' }
        Add-Warning ("GameDKCoreLatest is '$latest', not the folder of the console edition.$missing The console shader " +
            'compiler loads its compiler from that folder, and a build with the folder of another edition is not validated.') @(
            "In the PowerShell window that starts Unity, run: `$env:GameDKCoreLatest = '$folder\'",
            'Start Unity from that window. Do not change the machine value.')
    }
}

function Invoke-Main {
    if ($ProjectRoot -eq '') { $ProjectRoot = Join-Path $PSScriptRoot '..\..' }
    $script:root = [System.IO.Path]::GetFullPath($ProjectRoot)
    foreach ($value in @($GdkEdition, $ConsoleEdition)) {
        if ($value -ne '' -and $value -notmatch $EditionPattern) {
            throw "'$value' is not a GDK edition. Pass six digits, such as 260400."
        }
    }
    $editions = @(Get-GdkEditions)
    Write-Host "GDK setup of $root"
    Get-SdkLibraries
    Test-PcEdition $editions
    if ($Console -or (Test-Path -LiteralPath (Join-Path $root $ConsolePluginsRelative) -PathType Container)) {
        Test-ConsoleEdition $editions
    }

    if ($Warnings.Count -eq 0) {
        Write-Host 'RESULT PASS'
        return $ExitPass
    }
    $number = 0
    foreach ($warning in $Warnings) {
        $number++
        Write-Host "WARNING $number. $($warning.Text)" -ForegroundColor Yellow
        $step = 0
        foreach ($line in $warning.Fix) {
            $step++
            Write-Host "  Fix $step. $line"
        }
    }
    Write-Host "RESULT WARN: $($Warnings.Count) warning(s). See $BuildingDoc." -ForegroundColor Yellow
    return $ExitWarning
}

try {
    $exitCode = Invoke-Main
}
catch {
    Write-Host "Test-GdkSetup.ps1 stopped: $($_.Exception.Message)" -ForegroundColor Red
    $exitCode = $ExitError
}
exit $exitCode
