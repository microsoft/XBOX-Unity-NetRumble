<#
.SYNOPSIS
    Enables NetRumble's console overlay in a working tree: the console packages, the console package lock and the GDK
    edition of the console module, which the shared files never hold.

.DESCRIPTION
    The console build of NetRumble needs two Unity packages from Unity's XBOX forum, which no PC may need to resolve.
    So the shared manifest never names them. This script adds them to one working
    tree, for a console build there, and Disable-ConsoleOverlay.ps1 takes them out again. It runs these steps. A step
    runs only when every step before it passed.
    1. It reads the definition (netrumble-console-overlay.json) and refuses when the overlay is already enabled, when a
       Unity Editor has the project open, or when the GDK edition of the console build is not installed with its XBOX
       extensions (the GXDK). That edition is the one that the console modules ask for (moduleEdition), or -GdkEdition.
    2. It copies each package file from the packages folder into the project's out\console-overlay\packages folder,
       which Git ignores, and checks the SHA-256 of each copy against the definition. A file that is missing or has
       another hash stops the script, and the project stays unchanged.
    3. It keeps a copy of each shared file that the overlay changes or that the console Editor rewrites:
       Packages\manifest.json, Packages\packages-lock.json and ProjectSettings\ProjectVersion.txt.
    4. It writes the console manifest: the shared dependencies and a local tarball dependency for each console package,
       to the copy of step 2.
    5. It writes the lock record of the overlay into Packages\packages-lock.json, so that Unity resolves the recorded
       versions. Without a lock record, Unity resolves the packages and writes the lock (Save-ConsoleOverlayLock.ps1).
    6. With a -GdkEdition other than moduleEdition, it writes the GDK edition override of each console module, the file
       that the Player settings of the module write ("Override the default GDK version" in the module's documentation).
    7. It runs tools/gdk-setup/Test-GdkSetup.ps1 -Console, which warns about the GDK setup of the console build.

    Exit codes: 0 = enabled; 1 = a package file is missing or has another hash; 2 = configuration or environment error,
    or the overlay is already enabled.
    Works in Windows PowerShell 5.1 and PowerShell 7.

.PARAMETER ProjectRoot
    The Unity project. The default is the root of this repository.

.PARAMETER PackagesFolder
    Required. The folder that holds the package files from Unity's XBOX forum.

.PARAMETER Definition
    The overlay definition. The default is netrumble-console-overlay.json next to this script.

.PARAMETER GdkEdition
    The GDK edition of the console build, six digits. The default is the edition that the console modules ask for
    (moduleEdition of the definition), and the script then writes no override. Use another edition only when this PC
    does not have that one.
#>
[CmdletBinding()]
param(
    [string]$ProjectRoot = '',
    [string]$PackagesFolder = '',
    [string]$Definition = '',
    [string]$GdkEdition = ''
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'ConsoleOverlay.ps1')
. (Join-Path $PSScriptRoot '..\shared\GdkEditions.ps1')

$GdkSetupScript = Join-Path $PSScriptRoot '..\gdk-setup\Test-GdkSetup.ps1'

# Returns the reason that the edition cannot build for console, with the steps to fix it, or ''.
function Get-EditionProblem([string]$Edition, [string]$ModuleEdition) {
    $editions = @(Get-GdkEditions)
    $found = Get-GdkEdition $editions $Edition
    if ($null -ne $found -and $found.HasGxdk) { return '' }
    $installed = @($editions | Where-Object HasGxdk | ForEach-Object Edition)
    $list = if ($installed.Count -gt 0) { $installed -join ', ' } else { 'none' }
    $text = "GDK edition $Edition is not installed with its XBOX extensions (the GXDK). Installed with the GXDK: $list.`n" +
        "  Fix: install GDK edition $Edition with its XBOX extensions, then run the script again."
    if ($Edition -eq $ModuleEdition -and $installed.Count -gt 0) {
        $text += "`n  Or build with an installed edition: run the script again with -GdkEdition $($installed[-1])."
    }
    return $text
}

# Writes the override as the console module writes it: six digits and no line end. Throws IOException when it exists.
function New-OverrideFile([string]$Path, [string]$Edition) {
    $stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
    try {
        $bytes = [System.Text.Encoding]::ASCII.GetBytes($Edition)
        $stream.Write($bytes, 0, $bytes.Length)
    }
    finally {
        $stream.Dispose()
    }
}

function Copy-CheckedPackages([object[]]$Packages, [string]$SourceFolder, [string]$TargetFolder) {
    $problems = New-Object System.Collections.Generic.List[string]
    foreach ($package in $Packages) {
        $source = Join-Path $SourceFolder $package.file
        $target = Join-Path $TargetFolder $package.file
        try {
            Copy-Item -LiteralPath $source -Destination $target
        }
        catch [System.Management.Automation.ItemNotFoundException] {
            $problems.Add("$($package.file) is not in the packages folder.")
            continue
        }
        # The copy is what Unity reads, so the script checks the copy, not the source.
        $actual = Get-OverlayFileSha256 $target
        if ($actual -ne $package.sha256) {
            $problems.Add("$($package.file) has SHA-256 $actual, but the definition records $($package.sha256).")
        }
    }
    return [string[]]$problems.ToArray()
}

function Invoke-Main {
    if ($Definition -eq '') { $Definition = Get-OverlayDefaultDefinition }
    if ($ProjectRoot -eq '') { $ProjectRoot = Get-OverlayDefaultProjectRoot }
    $root = [System.IO.Path]::GetFullPath($ProjectRoot)
    $overlay = Read-ConsoleOverlay $Definition
    if ($PackagesFolder -eq '') {
        Write-Host 'REFUSED: no -PackagesFolder. Pass the folder that holds the package files of the definition.' -ForegroundColor Red
        return $ExitConfiguration
    }

    if ($null -ne (Read-OverlayState $root)) {
        Write-Host "REFUSED: the console overlay is already enabled in $root. Run Disable-ConsoleOverlay.ps1 first." -ForegroundColor Red
        return $ExitConfiguration
    }
    if (Test-UnityProjectOpen $root) {
        Write-Host "REFUSED: a Unity Editor has $root open. Close it, then run the script again." -ForegroundColor Red
        return $ExitConfiguration
    }
    $override = $overlay.gdkEditionOverride
    $moduleEdition = [string]$override.moduleEdition
    if ($GdkEdition -eq '') { $GdkEdition = $moduleEdition }
    if ($GdkEdition -notmatch $OverlayEditionPattern) {
        Write-Host "REFUSED: '$GdkEdition' is not a GDK edition. Pass six digits, such as $moduleEdition." -ForegroundColor Red
        return $ExitConfiguration
    }
    $editionProblem = Get-EditionProblem $GdkEdition $moduleEdition
    if ($editionProblem -ne '') {
        Write-Host "REFUSED: $editionProblem" -ForegroundColor Red
        return $ExitConfiguration
    }
    $overrideFiles = @()
    if ($GdkEdition -ne $moduleEdition) { $overrideFiles = @($override.files | ForEach-Object { [string]$_ }) }
    $consoleManifest = Get-ConsoleManifestText (Read-TextWithoutCr (Join-Path $root $OverlayManifestRelative)) @($overlay.packages)
    $recordText = $null
    try {
        $recordText = Read-TextWithoutCr (Join-Path $PSScriptRoot $overlay.lockRecord)
    }
    catch [System.IO.FileNotFoundException] {
        Write-Host "No lock record ($($overlay.lockRecord)) yet: Unity resolves the console packages and writes the lock. Record it with Save-ConsoleOverlayLock.ps1." -ForegroundColor Yellow
    }

    $stateFolder = Get-OverlayStateFolder $root
    try {
        [void](New-Item -ItemType Directory -Path $stateFolder)
    }
    catch [System.IO.IOException] {
        Write-Host "REFUSED: $stateFolder exists without an enabled overlay. Delete it, then run the script again." -ForegroundColor Red
        return $ExitConfiguration
    }
    $packageFolder = Join-Path $stateFolder $OverlayPackageFolderName
    [void](New-Item -ItemType Directory -Path $packageFolder)
    $problems = @(Copy-CheckedPackages @($overlay.packages) $PackagesFolder $packageFolder)
    if ($problems.Count -gt 0) {
        Remove-Item -LiteralPath $stateFolder -Recurse -Force
        Write-Host 'FAILED: the console packages do not match the definition, so the project is unchanged.' -ForegroundColor Red
        $problems | ForEach-Object { Write-Host "  - $_" }
        Write-Host "  Fix: put the package files of the definition in $PackagesFolder, or pass -PackagesFolder with the folder that holds them."
        return $ExitCheckFailed
    }
    $existing = @($override.files | Where-Object { Test-Path -LiteralPath (Join-Path $root ([string]$_).Replace('/', '\')) })
    if ($existing.Count -gt 0) {
        Remove-Item -LiteralPath $stateFolder -Recurse -Force
        Write-Host "REFUSED: $($existing -join ', ') already exists. A Player setting of the console module wrote it." -ForegroundColor Red
        Write-Host '  Fix: delete it, then run the script again. To choose the edition, pass -GdkEdition.'
        return $ExitConfiguration
    }
    $written = New-Object System.Collections.Generic.List[string]
    try {
        foreach ($file in $overrideFiles) {
            $path = Join-Path $root $file.Replace('/', '\')
            New-OverrideFile $path $GdkEdition
            $written.Add($path)
        }
    }
    catch {
        $written | ForEach-Object { Remove-Item -LiteralPath $_ -Force }
        Remove-Item -LiteralPath $stateFolder -Recurse -Force
        Write-Host "FAILED: the script could not write the GDK edition override: $($_.Exception.Message)" -ForegroundColor Red
        Write-Host '  The project is unchanged. Fix the cause, then run the script again.'
        return $ExitCheckFailed
    }

    $backupFolder = Join-Path $stateFolder $OverlayBackupFolderName
    foreach ($relative in $OverlaySharedFiles) {
        $backup = Join-Path $backupFolder $relative
        [void](New-Item -ItemType Directory -Path (Split-Path $backup -Parent) -Force)
        Copy-Item -LiteralPath (Join-Path $root $relative) -Destination $backup
    }
    # The state comes before the first change of a shared file, so that Disable-ConsoleOverlay.ps1 can always restore.
    $state = [ordered]@{
        tool          = $OverlayTool
        definition    = Get-OverlayFileSha256 $Definition
        unityEditor   = [string]$overlay.unityEditor
        sharedFiles   = $OverlaySharedFiles
        overrideFiles = $overrideFiles
        overrideText  = $GdkEdition
        lockRecorded  = ($null -ne $recordText)
    }
    Write-TextLf (Join-Path $stateFolder $OverlayStateFileName) ($state | ConvertTo-Json)

    Write-TextLf (Join-Path $root $OverlayManifestRelative) $consoleManifest
    if ($null -ne $recordText) {
        Write-TextLf (Join-Path $root $OverlayLockRelative) $recordText
    }

    Write-Host "Enabled the console overlay in $root" -ForegroundColor Green
    Write-Host "  Packages: $((@($overlay.packages) | ForEach-Object { "$($_.name) $($_.version)" }) -join ', '), each copy checked against its SHA-256."
    Write-Host "  Lock: $(if ($null -ne $recordText) { "the lock record $($overlay.lockRecord)" } else { 'none recorded; Unity resolves it' })."
    if ($overrideFiles.Count -gt 0) {
        Write-Host "  GDK edition of the console build: $GdkEdition in place of $moduleEdition ($($overrideFiles -join ', '))."
    }
    else {
        Write-Host "  GDK edition of the console build: $GdkEdition, the edition that the console modules ask for."
    }
    Write-Host "  Open the project only with Unity $($overlay.unityEditor). Run Disable-ConsoleOverlay.ps1 after the console build."
    Write-Host ''
    # The setup check only warns, so its exit code does not change the result.
    $null = & $GdkSetupScript -ProjectRoot $root -Console -ConsoleEdition $GdkEdition
    return $ExitDone
}

try {
    $exitCode = Invoke-Main
}
catch {
    Write-Host "FAILED: $($_.Exception.Message)" -ForegroundColor Red
    $exitCode = $ExitConfiguration
}
exit $exitCode
