# Reads the GDK editions from the registry keys that the GDK installer writes, the keys that GDK Discovery reads
# (GdkRegistryData.GetGDKData). Works in Windows PowerShell 5.1 and PowerShell 7.

$GdkReleasesUrl = 'https://github.com/microsoft/GDK/releases'

function Test-GdkPart($EditionKey, [string]$Part) {
    $key = $EditionKey.OpenSubKey($Part)
    if ($null -eq $key) { return $false }
    try { return $null -ne $key.GetValue('EditionVersionFriendlyName') } finally { $key.Dispose() }
}

function Get-GdkInstallRoot($EditionKey) {
    foreach ($part in @('GRDK', 'GXDK')) {
        $roots = $EditionKey.OpenSubKey("$part\Installed Roots")
        if ($null -eq $roots) { continue }
        try {
            $root = [string]$roots.GetValue('GDKInstallPath')
            if ($root -ne '') { return $root }
        }
        finally { $roots.Dispose() }
    }
    return ''
}

# One object for each registered edition. HasGrdk: the PC libraries are in <Root>\<Edition>\windows\bin\x64.
# HasGxdk: the console libraries are in <Root>\<Edition>\xbox\bin\x64. NoGrdkKey: the edition has PCDev or XboxDev
# keys and no GRDK key, the default layout of GDK 2610, which makes GDK Discovery 1.3.0 throw a null reference.
function Get-GdkEditions {
    $software = if ([Environment]::Is64BitOperatingSystem) { 'SOFTWARE\WOW6432Node' } else { 'SOFTWARE' }
    $gdkKey = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey("$software\Microsoft\GDK")
    if ($null -eq $gdkKey) { return @() }
    $editions = New-Object System.Collections.Generic.List[object]
    try {
        foreach ($name in ($gdkKey.GetSubKeyNames() | Sort-Object)) {
            if ($name -notmatch '^[0-9]{6}$') { continue }
            $editionKey = $gdkKey.OpenSubKey($name)
            try {
                $root = Get-GdkInstallRoot $editionKey
                $folder = if ($root -ne '') { Join-Path $root $name } else { '' }
                $grdkKey = $editionKey.OpenSubKey('GRDK')
                if ($null -ne $grdkKey) { $grdkKey.Dispose() }
                $editions.Add([pscustomobject]@{
                    Edition = $name
                    Folder  = $folder
                    HasGrdk = (Test-GdkPart $editionKey 'GRDK') -and $folder -ne '' -and
                        (Test-Path -LiteralPath (Join-Path $folder 'windows\bin\x64') -PathType Container)
                    HasGxdk = (Test-GdkPart $editionKey 'GXDK') -and $folder -ne '' -and
                        (Test-Path -LiteralPath (Join-Path $folder 'xbox\bin\x64') -PathType Container)
                    NoGrdkKey = ($null -eq $grdkKey) -and
                        ((Test-GdkPart $editionKey 'PCDev') -or (Test-GdkPart $editionKey 'XboxDev'))
                })
            }
            finally { $editionKey.Dispose() }
        }
    }
    finally { $gdkKey.Dispose() }
    return $editions.ToArray()
}

function Get-GdkEdition([object[]]$Editions, [string]$Edition) {
    return @($Editions | Where-Object { $_.Edition -eq $Edition }) | Select-Object -First 1
}
