<#
.SYNOPSIS
    Disables NetRumble's console overlay in a working tree: compares the package lock of the console build with the lock
    record, and gives the shared files back.

.DESCRIPTION
    The other half of Enable-ConsoleOverlay.ps1. Run it after the console build, with the Unity Editor closed. It runs
    these steps:
    1. It refuses when a Unity Editor has the project open.
    2. It compares Packages\packages-lock.json, as Unity resolved it with the console packages, with the lock record of
       the overlay, and prints each package that differs.
    3. It puts back the copies of Packages\manifest.json, Packages\packages-lock.json and
       ProjectSettings\ProjectVersion.txt that Enable-ConsoleOverlay.ps1 kept.
    4. It deletes each GDK edition override file that the overlay wrote, when the file still holds what the overlay
       wrote, and the overlay's folder out\console-overlay.

    Exit codes: 0 = disabled, and the lock matched the record; 3 = disabled, but the lock differed from the record or
    no record exists; 2 = configuration or environment error, and nothing changed.
    Works in Windows PowerShell 5.1 and PowerShell 7.

.PARAMETER ProjectRoot
    The Unity project. The default is the root of this repository.

.PARAMETER Definition
    The overlay definition. The default is netrumble-console-overlay.json next to this script.
#>
[CmdletBinding()]
param(
    [string]$ProjectRoot = '',
    [string]$Definition = ''
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'ConsoleOverlay.ps1')


function Invoke-Main {
    if ($Definition -eq '') { $Definition = Get-OverlayDefaultDefinition }
    if ($ProjectRoot -eq '') { $ProjectRoot = Get-OverlayDefaultProjectRoot }
    $root = [System.IO.Path]::GetFullPath($ProjectRoot)
    $overlay = Read-ConsoleOverlay $Definition
    $state = Read-OverlayState $root
    if ($null -eq $state) {
        Write-Host "The console overlay is not enabled in $root. Nothing changed."
        return $ExitDone
    }
    if (Test-UnityProjectOpen $root) {
        Write-Host "REFUSED: a Unity Editor has $root open. Close it, then run the script again." -ForegroundColor Red
        return $ExitConfiguration
    }

    $recordText = $null
    try {
        $recordText = Read-TextWithoutCr (Join-Path $PSScriptRoot $overlay.lockRecord)
    }
    catch [System.IO.FileNotFoundException] {
        $recordText = $null
    }
    $differences = @()
    if ($null -ne $recordText) {
        $differences = @(Compare-PackageLock $recordText (Read-TextWithoutCr (Join-Path $root $OverlayLockRelative)))
    }
    $stateFolder = Get-OverlayStateFolder $root
    foreach ($relative in @($state.sharedFiles)) {
        Copy-Item -LiteralPath (Join-Path (Join-Path $stateFolder $OverlayBackupFolderName) $relative) -Destination (Join-Path $root $relative) -Force
    }
    # An overlay enabled by an older version of the script recorded one file as overrideFile.
    $files = if ($null -ne $state.PSObject.Properties['overrideFiles']) { @($state.overrideFiles) } else { @($state.overrideFile) }
    foreach ($file in $files) {
        $overrideFile = Join-Path $root ([string]$file).Replace('/', '\')
        try {
            $overrideText = [System.IO.File]::ReadAllText($overrideFile)
            if ($overrideText.Trim() -eq [string]$state.overrideText) {
                Remove-Item -LiteralPath $overrideFile
            }
            else {
                Write-Host "$file changed after the overlay wrote it, so the script left it. Delete it if you do not need it." -ForegroundColor Yellow
            }
        }
        catch [System.IO.FileNotFoundException] {
            Write-Host "$file was already gone."
        }
    }
    Remove-Item -LiteralPath $stateFolder -Recurse -Force

    Write-Host "Disabled the console overlay in $root. The shared manifest, lock and project version are back." -ForegroundColor Green
    if ($null -eq $recordText) {
        Write-Host "No lock record ($($overlay.lockRecord)) exists, so the script compared no lock." -ForegroundColor Yellow
        return $ExitLockDiffers
    }
    if ($differences.Count -gt 0) {
        Write-Host "The console build's package lock differs from the lock record in $($differences.Count) package(s):" -ForegroundColor Yellow
        $differences | ForEach-Object { Write-Host "  - $_" }
        return $ExitLockDiffers
    }
    Write-Host "The console build's package lock matched the lock record $($overlay.lockRecord)."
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
