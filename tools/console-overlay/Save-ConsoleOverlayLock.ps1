<#
.SYNOPSIS
    Records the package lock of a console build as the lock record of NetRumble's console overlay.

.DESCRIPTION
    Run it while the overlay is enabled, after a console build in which Unity resolved the console packages, and with
    the Unity Editor closed. It copies Packages\packages-lock.json of the project, with LF line ends, into the lock
    record next to this script, and prints the differences from the record before. Commit the record: the next
    Enable-ConsoleOverlay.ps1 gives Unity that lock, so each console build resolves the same versions.

    Exit codes: 0 = recorded; 2 = configuration or environment error, such as an overlay that is not enabled.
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
    if ($null -eq (Read-OverlayState $root)) {
        Write-Host "REFUSED: the console overlay is not enabled in $root, so its lock is not a console lock." -ForegroundColor Red
        return $ExitConfiguration
    }
    if (Test-UnityProjectOpen $root) {
        Write-Host "REFUSED: a Unity Editor has $root open. Close it, then run the script again." -ForegroundColor Red
        return $ExitConfiguration
    }

    $projectLock = Read-TextWithoutCr (Join-Path $root $OverlayLockRelative)
    foreach ($package in @($overlay.packages)) {
        if ($projectLock -notmatch ('"' + [regex]::Escape([string]$package.name) + '"\s*:')) {
            Write-Host "REFUSED: the project's lock has no $($package.name). Build once with the overlay, so that Unity resolves it." -ForegroundColor Red
            return $ExitConfiguration
        }
    }
    $recordPath = Join-Path $PSScriptRoot $overlay.lockRecord
    try {
        $differences = @(Compare-PackageLock (Read-TextWithoutCr $recordPath) $projectLock)
        Write-Host "Differences from the record before: $($differences.Count)."
        $differences | ForEach-Object { Write-Host "  - $_" }
    }
    catch [System.IO.FileNotFoundException] {
        Write-Host 'No record existed before.'
    }
    Write-TextLf $recordPath $projectLock
    $count = @(($projectLock | ConvertFrom-Json).dependencies.PSObject.Properties).Count
    Write-Host "Recorded the console lock in $recordPath ($count packages)." -ForegroundColor Green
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
