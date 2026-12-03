<#
.SYNOPSIS
    The constants and the steps that NetRumble's package tools share: makepkg, the release check, the layout and its
    filter, the input checks of the output folder and of the key, the validator log and the records of the files.

.DESCRIPTION
    New-PcPackage.ps1 and New-ConsolePackage.ps1 dot-source this file, so that each shared step has one home. It defines
    constants and functions only, and it runs nothing. tools/package/README.md explains the tools.
    Works in Windows PowerShell 5.1 and PowerShell 7.
#>

$ExitPass = 0
$ExitCheckFailed = 1
$ExitError = 2

$RepoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$ReleaseCheckScript = Join-Path $RepoRoot 'tools\release-check\Invoke-ReleaseCheck.ps1'
$UnityBuildScript = Join-Path $RepoRoot 'tools\unity-build\Invoke-UnityBuild.ps1'
$NetRumbleProject = $RepoRoot
$ReleaseProfile = 'gdk-player'

# Each GDK player build writes this script into the project, and the Editorless build stops on it
# (docs/troubleshooting.md, "A new Assets/GDKSettings.cs file appears").
$GeneratedGdkScript = Join-Path $NetRumbleProject 'Assets\GDKSettings.cs'
# The file that names the GDK edition of a PC build. The edition of the commit is the validated edition.
$GdkEditionFile = 'Assets/Plugins/GDK/GdkEdition.json'
$GdkEditionDoc = 'docs/building.md, "The GDK edition"'
$ContentListName = 'content-files.txt'
$ValidatorDll = 'SubmissionValidator.dll'
$KeyMask = '<key file>'

# Unity's IL2CPP build keeps the files that must not ship in folders whose names hold these words. Unity's GDK tools drop
# their file groups from the layout (WindowsPlatformBuilder.cs, lines 456-470 in com.unity.microsoft.gdk.tools 1.7.0).
$DoNotShipWords = @('DontShipItWithYourGame', 'DoNotShip')
$DllOnlyFolders = @('.\XBOX-Unity-NetRumble_Data\Plugins\x86_64', '.\XBOX-Unity-NetRumble_Data\Managed')
# Caller paths become full paths first, without a separator at the end: makepkg gets each path as one argument, and a
# backslash before the closing quote of an argument would escape the quote.
function Resolve-CallerPath([string]$Path) {
    $full = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
    if ($full.Length -gt 3) {
        $full = $full.TrimEnd('\', '/')
    }
    return $full
}

function Test-Inside([string]$Path, [string]$Parent) {
    $parentWithSeparator = $Parent.TrimEnd('\', '/') + '\'
    return $Path.Equals($Parent, [StringComparison]::OrdinalIgnoreCase) -or
        $Path.StartsWith($parentWithSeparator, [StringComparison]::OrdinalIgnoreCase)
}

# A name from the build manifest must name one file or folder, never a path.
function Test-PlainName([string]$Name) {
    return $Name -ne '' -and $Name -ne '.' -and $Name -ne '..' -and
        $Name.IndexOfAny([System.IO.Path]::GetInvalidFileNameChars()) -lt 0
}

function Write-Step([string]$Text) {
    Write-Host ''
    Write-Host "== $Text"
}

function Write-Problems([System.Collections.Generic.List[string]]$Problems) {
    foreach ($problem in $Problems) {
        Write-Host "  problem: $problem"
    }
}

function Read-XmlText([string]$Text) {
    # The layout and the validator log are files of makepkg, but the reader still refuses a DTD and never fetches a file.
    $settings = New-Object System.Xml.XmlReaderSettings
    $settings.DtdProcessing = [System.Xml.DtdProcessing]::Prohibit
    $settings.XmlResolver = $null
    $reader = [System.Xml.XmlReader]::Create((New-Object System.IO.StringReader $Text), $settings)
    try {
        $document = New-Object System.Xml.XmlDocument
        $document.XmlResolver = $null
        $document.Load($reader)

        # The comma keeps PowerShell from unrolling the document into its child nodes.
        return , $document
    }
    finally {
        $reader.Dispose()
    }
}

function Get-GitState([string]$Folder) {
    # Windows PowerShell 5.1 turns native stderr into terminating errors when ErrorActionPreference is Stop.
    $ErrorActionPreference = 'Continue'
    $commit = & git -C $Folder rev-parse HEAD 2>$null
    if ($LASTEXITCODE -ne 0) {
        return $null
    }
    $changes = @(& git -C $Folder status --porcelain 2>$null)
    if ($LASTEXITCODE -ne 0) {
        return $null
    }
    $paths = @($changes | ForEach-Object { "$_".Substring(3) })
    return [pscustomobject]@{ Commit = "$commit".Trim(); Clean = ($changes.Count -eq 0); Changes = $paths }
}

function Find-MakePkg {
    try {
        $gdk = (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\GDK' -Name 'GRDKInstallPath').GRDKInstallPath
    }
    catch {
        return ''
    }
    return Join-Path $gdk 'bin\makepkg.exe'
}

# Checks that this repository is at the commit of the build, with a working tree that holds no change, so the package comes
# from one commit. $AllowedChange is the one changed path that the run accepts, or empty.
function Test-RepositoryCommit([string]$BuildCommit, [System.Collections.Generic.List[string]]$Problems, [string]$AllowedChange = '') {
    $repository = Get-GitState $RepoRoot
    if ($null -eq $repository) {
        $Problems.Add('Git gives no commit for this repository. The package records the commit of its tools.')
    }
    elseif ($repository.Commit -ne $BuildCommit) {
        $Problems.Add("The build is of commit $BuildCommit, but this repository is at $($repository.Commit). A package comes from one commit: check out the commit of the build, or build again.")
    }
    elseif (-not $repository.Clean -and -not (Test-OnlyChange $repository.Changes $AllowedChange)) {
        $Problems.Add('The working tree of this repository has changes that no commit has. Commit them, or put them away, first.')
    }
}

# True when the only changed path is $AllowedChange.
function Test-OnlyChange([string[]]$Changes, [string]$AllowedChange) {
    return $AllowedChange -ne '' -and @($Changes).Count -eq 1 -and "$(@($Changes)[0])" -eq $AllowedChange
}

# Checks the GDK edition of the build. A build of another edition than the validated one needs -GdkEdition with that
# edition, so that nobody packs it by mistake. Returns true when the run accepts a build of another edition.
function Test-GdkEdition($Manifest, [string]$Chosen, [System.Collections.Generic.List[string]]$Problems) {
    $edition = "$($Manifest.gdkEdition)"
    if ($Chosen -ne '' -and $Chosen -ne $edition) {
        $Problems.Add("-GdkEdition names GDK edition $Chosen, but the build used edition $edition. Fix: pass -GdkEdition $edition, or remove -GdkEdition to package only a build of the validated edition.")
        return $false
    }
    if ($Manifest.gdkEditionValidated) {
        return $false
    }
    if ($Chosen -eq '') {
        $Problems.Add("The build used GDK edition $edition, which is not the validated edition. Fix: build again with the validated edition ($GdkEditionDoc). To package this build on purpose, add -GdkEdition $edition.")
        return $false
    }
    return $true
}

# Checks that the output folder is new or empty, and outside the build folder.
function Test-OutputFolder($Paths, [System.Collections.Generic.List[string]]$Problems) {
    if (Test-Inside $Paths.Output $Paths.Build) {
        $Problems.Add('The output folder is inside the build folder. Choose a folder outside it.')
    }
    elseif (Test-Inside $Paths.Build $Paths.Output) {
        $Problems.Add('The build folder is inside the output folder. Choose another output folder.')
    }
    elseif ([System.IO.File]::Exists($Paths.Output)) {
        $Problems.Add('The output folder is a file.')
    }
    elseif ([System.IO.Directory]::Exists($Paths.Output) -and @(Get-ChildItem -LiteralPath $Paths.Output -Force).Count -gt 0) {
        $Problems.Add('The output folder is not empty. The package tool needs a new or empty folder, so that no file of an earlier package mixes in.')
    }
}

# Checks the stable key, when the run has one: an LEKB file outside the repository, the build folder and the output folder.
# The messages never name the path of the key file.
function Test-KeyFile($Paths, [System.Collections.Generic.List[string]]$Problems) {
    if ($Paths.Key -ne '') {
        if (-not [System.IO.File]::Exists($Paths.Key)) {
            $Problems.Add('The key file does not exist.')
        }
        elseif ([System.IO.Path]::GetExtension($Paths.Key) -ne '.lekb') {
            $Problems.Add('The key file is not an LEKB file from "makepkg genkey".')
        }
        foreach ($folder in @($RepoRoot, $Paths.Build, $Paths.Output)) {
            if (Test-Inside $Paths.Key $folder) {
                $Problems.Add('The key file is inside the repository, the build folder or the output folder. Keep it outside all three.')
                break
            }
        }
    }
}

# Checks that makepkg is there, and that the project has no script of an earlier GDK player build, which stops the Editorless
# build of the release check.
function Test-PackageTools($Paths, [System.Collections.Generic.List[string]]$Problems) {
    if ($Paths.MakePkg -eq '' -or -not [System.IO.File]::Exists($Paths.MakePkg)) {
        $Problems.Add('makepkg.exe was not found. Install the GDK, or name the file with -MakePkg.')
    }
    if ([System.IO.File]::Exists($GeneratedGdkScript)) {
        $Problems.Add('Assets/GDKSettings.cs is there. The GDK player build wrote it, and the Editorless build of the release check stops on it. Delete it and its .meta file (docs/troubleshooting.md, "A new Assets/GDKSettings.cs file appears").')
    }
}
# Runs makepkg with an argument array, so no value is read as a command. The key file's path and name are masked in the
# command and in every line of output, and the function returns makepkg's exit code.
function Invoke-MakePkg([string]$Tool, [string[]]$Arguments, [string]$Secret) {
    $shown = foreach ($argument in $Arguments) {
        if ($Secret -ne '' -and $argument -eq $Secret) { $KeyMask } else { $argument }
    }
    Write-Host "makepkg $($shown -join ' ')"

    $secretName = ''
    if ($Secret -ne '') {
        $secretName = [System.IO.Path]::GetFileName($Secret)
    }
    $ErrorActionPreference = 'Continue'
    & $Tool @Arguments 2>&1 | ForEach-Object {
        $line = "$_"
        if ($Secret -ne '') {
            $line = [regex]::Replace($line, [regex]::Escape($Secret), $KeyMask, 'IgnoreCase')
            $line = [regex]::Replace($line, [regex]::Escape($secretName), $KeyMask, 'IgnoreCase')
        }
        Write-Host $line
    }
    return $LASTEXITCODE
}

# Runs one check of tools/release-check in this process, with its output on the screen, and returns its exit code.
function Invoke-ReleaseCheck([hashtable]$Parameters) {
    & $ReleaseCheckScript @Parameters | Out-Host
    return $LASTEXITCODE
}

# The exit code of this tool for a failed step: an environment error stays one, and any other failure fails the package.
function Get-FailureExit([int]$StepExit) {
    if ($StepExit -eq $ExitError) {
        return $ExitError
    }
    return $ExitCheckFailed
}

# Builds NetRumble's release profile with the Editorless build into its own folder, then runs the release check of the code
# and of the build on it. The new build compiles the source of this commit, so the checks never judge an older build. The
# check of the build judges the kind of release player that $PlayerProfile names: pc or console. $UnityDataDir names
# the Editor\Data folder of a Unity install outside the Unity Hub folder; empty means the Unity Hub folder.
function Invoke-ReleaseChecks($Paths, [string]$PlayerProfile = 'pc', [string]$UnityDataDir = '') {
    $editorless = Join-Path $Paths.Output 'editorless'
    $unityBuild = @{ ProjectRoot = $NetRumbleProject; BuildProfile = $ReleaseProfile; OutputDir = $editorless }
    if ($UnityDataDir -ne '') {
        $unityBuild.UnityDataDir = $UnityDataDir
    }
    & $UnityBuildScript @unityBuild | Out-Host
    if ($LASTEXITCODE -ne 0) {
        Write-Host "  The Editorless build of the profile $ReleaseProfile failed."
        return Get-FailureExit $LASTEXITCODE
    }
    $buildCheck = @{ Command = 'build'; Repo = $RepoRoot; Editorless = $editorless; BuildFolder = $Paths.Build }
    if ($PlayerProfile -ne 'pc') {
        $buildCheck.Profile = $PlayerProfile
    }
    foreach ($parameters in @(
            @{ Command = 'code'; Repo = $RepoRoot; Editorless = $editorless },
            $buildCheck)) {
        $checkExit = Invoke-ReleaseCheck $parameters
        if ($checkExit -ne 0) {
            Write-Host "  The release check ""$($parameters.Command)"" did not pass."
            return Get-FailureExit $checkExit
        }
    }
    return $ExitPass
}

function Test-DoNotShip([string]$SourcePath) {
    foreach ($word in $DoNotShipWords) {
        if ($SourcePath.IndexOf($word, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            return $true
        }
    }
    return $false
}

# Removes the file groups of the folders that must not ship, saves the layout, and returns the removed source paths.
function Remove-DoNotShipGroups([string]$LayoutPath) {
    $text = [System.IO.File]::ReadAllText($LayoutPath)

    # makepkg genmap can write a bare '&' from a folder name. Unity's GDK tools escape it before they read the layout.
    $text = [regex]::Replace($text, '&(?!amp;|lt;|gt;|quot;|apos;|#)', '&amp;')
    $layout = Read-XmlText $text

    $removed = New-Object System.Collections.Generic.List[string]
    foreach ($group in @($layout.SelectNodes('//*[local-name()="FileGroup"]'))) {
        $source = $group.GetAttribute('SourcePath')
        if (Test-DoNotShip $source) {
            [void]$group.ParentNode.RemoveChild($group)
            $removed.Add($source)
        }
        elseif (
            $DllOnlyFolders -contains $source.Replace('/', '\').TrimEnd('\') -and
            $group.GetAttribute('Include') -eq '*.*'
        ) {
            $group.SetAttribute('Include', '*.dll')
        }
    }
    $layout.Save($LayoutPath)
    return , $removed
}

# The folder of a file group's source: an absolute path, or a path in the content folder. A path that leaves the content
# folder gives an empty result.
function Resolve-SourceFolder([string]$SourcePath, [string]$ContentFolder) {
    if ($SourcePath -match '^[A-Za-z]:[\\/]' -or $SourcePath.StartsWith('\\')) {
        return $SourcePath
    }
    $relative = $SourcePath
    if ($relative.StartsWith('.\') -or $relative.StartsWith('./')) {
        $relative = $relative.Substring(2)
    }
    $relative = $relative.TrimStart('\', '/')
    $full = [System.IO.Path]::GetFullPath((Join-Path $ContentFolder $relative)).TrimEnd('\', '/')
    if (Test-Inside $full $ContentFolder) {
        return $full
    }
    return ''
}

# The path of a file in the package: the destination folder of its file group and its name, with backslashes and no
# separator at the start. makepkg genmap writes the destination folders from the root of the content, such as "." and
# ".\XBOX-Unity-NetRumble_Data". A destination that leaves the root of the package gives an empty result.
function Join-PackagePath([string]$DestinationPath, [string]$Name) {
    $parts = New-Object System.Collections.Generic.List[string]
    foreach ($part in $DestinationPath.Replace('/', '\').Split('\')) {
        if ($part -eq '..') {
            return ''
        }
        if ($part -ne '' -and $part -ne '.') {
            $parts.Add($part)
        }
    }
    $parts.Add($Name)
    return $parts -join '\'
}

# Every file that the layout maps, with its path in the package, in ordinal order. A file group is not recursive: it maps
# the files of one folder that match its Include pattern (the deployment package schema of the GDK).
function Get-LayoutFiles([string]$LayoutPath, [string]$ContentFolder, [System.Collections.Generic.List[string]]$Problems) {
    $layout = Read-XmlText ([System.IO.File]::ReadAllText($LayoutPath))
    $files = New-Object System.Collections.Generic.List[object]
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)

    foreach ($group in @($layout.SelectNodes('//*[local-name()="FileGroup"]'))) {
        $sourcePath = $group.GetAttribute('SourcePath')
        $include = $group.GetAttribute('Include')
        $folder = Resolve-SourceFolder $sourcePath $ContentFolder
        if ($folder -eq '' -or -not [System.IO.Directory]::Exists($folder)) {
            $Problems.Add("The layout has a file group whose source folder is missing or outside the content: $sourcePath")
            continue
        }
        if ($include -eq '') {
            $Problems.Add("The layout has a file group with no Include pattern: $sourcePath")
            continue
        }
        try {
            $matched = [System.IO.Directory]::GetFiles($folder, $include)
        }
        catch [System.ArgumentException] {
            $Problems.Add("The layout has a file group with an Include pattern that the tool cannot read: $include")
            continue
        }
        $destination = $group.GetAttribute('DestinationPath')
        if ((Join-PackagePath $destination 'file') -eq '') {
            $Problems.Add("The layout has a file group whose destination leaves the root of the package: $destination")
            continue
        }
        foreach ($file in $matched) {
            $packagePath = Join-PackagePath $destination ([System.IO.Path]::GetFileName($file))
            if ($seen.Add($packagePath)) {
                $files.Add([pscustomobject]@{ Path = $packagePath; Source = $file })
            }
            else {
                $Problems.Add("The layout maps $packagePath twice.")
            }
        }
    }

    $sorted = $files.ToArray()
    $keys = [string[]]@($sorted | ForEach-Object { $_.Path })
    [Array]::Sort($keys, $sorted, [StringComparer]::Ordinal)
    return , $sorted
}

# The Identity elements of a game configuration. The comma keeps PowerShell from unrolling a list of one element into the
# element, whose indexer reads child elements by name.
function Get-IdentityElements([System.Xml.XmlDocument]$GameConfig) {
    return , @($GameConfig.SelectNodes('/*[local-name()="Game"]/*[local-name()="Identity"]'))
}

# The version of the package that a game configuration names: Identity/@Version, or an empty text when the file has no
# single Identity element.
function Read-GameConfigVersion([string]$Path) {
    $identities = Get-IdentityElements (Read-XmlText ([System.IO.File]::ReadAllText($Path)))
    if ($identities.Count -ne 1) {
        return ''
    }
    return $identities[0].GetAttribute('Version')
}

# The result of the Submission Validator's log in a folder: the result, the failures with their texts, and the warnings with
# their IDs, such as ILI_XvcSizeCheckSkipped.
function Read-ValidatorLog([string]$PackageFolder, [string[]]$Masked) {
    $logs = @(Get-ChildItem -LiteralPath $PackageFolder -Filter 'Validator_*.xml' -File -ErrorAction SilentlyContinue)
    if ($logs.Count -ne 1) {
        return [pscustomobject]@{ Log = ''; Result = "no single log ($($logs.Count) found)"; Failures = -1; Warnings = -1; EngineVersion = ''; FailureTexts = @(); WarningIds = @() }
    }

    $log = Read-XmlText ([System.IO.File]::ReadAllText($logs[0].FullName))
    $resultNode = $log.SelectSingleNode('//*[local-name()="validatorrun"]/*[local-name()="result"]')
    $engineNode = $log.SelectSingleNode('//*[local-name()="engineversion"]')
    $failureNodes = @($log.SelectNodes('//*[local-name()="failure"]'))
    $warningNodes = @($log.SelectNodes('//*[local-name()="warning"]'))

    # A warning names its message by the attribute Id. The text of a warning is not kept, because it can name a path.
    $warningIds = foreach ($node in $warningNodes) {
        $id = $node.GetAttribute('Id')
        if ($id -eq '') { '(no Id)' } else { $id }
    }

    # The failure texts name files with full paths, which can hold the name of the user's own folder.
    $texts = foreach ($node in ($failureNodes | Select-Object -First 20)) {
        $text = $node.InnerText.Trim()
        foreach ($path in $Masked) {
            $text = [regex]::Replace($text, [regex]::Escape($path), '<folder>', 'IgnoreCase')
        }
        $text
    }

    $result = ''
    if ($null -ne $resultNode) {
        $result = $resultNode.InnerText.Trim()
    }
    $engine = ''
    if ($null -ne $engineNode) {
        $engine = $engineNode.InnerText.Trim()
    }
    return [pscustomobject]@{
        Log = $logs[0].Name
        Result = $result
        Failures = $failureNodes.Count
        Warnings = $warningNodes.Count
        EngineVersion = $engine
        FailureTexts = @($texts)
        WarningIds = @($warningIds)
    }
}

function Get-Sha256([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Get-FileRecord([string]$Path, [string]$Name) {
    return [ordered]@{
        path = $Name
        bytes = (Get-Item -LiteralPath $Path).Length
        sha256 = Get-Sha256 $Path
    }
}

function Get-FileVersion([string]$Path) {
    if (-not [System.IO.File]::Exists($Path)) {
        return 'missing'
    }
    $version = (Get-Item -LiteralPath $Path).VersionInfo.FileVersion
    if ($null -eq $version -or $version -eq '') {
        return 'unknown'
    }
    return $version
}
