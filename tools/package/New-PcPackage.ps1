<#
.SYNOPSIS
    Makes the PC package of a NetRumble release build with makepkg: the layout, the validation, the package and its
    manifest.

.DESCRIPTION
    The package tool of NetRumble's release builds (docs/building.md, "Make a package"). It takes the output folder of the release
    build method (NetRumble.Editor.Build.ReleaseBuild), which holds the build manifest release-build.json and the folder
    "player", and it runs these steps. A step runs only when every step before it passed.
    1. The input checks: the build manifest, the GDK edition of the build, the same commit for the build and for this
       repository, clean working trees, the player and its symbol folder, makepkg, a new or empty output folder, a key
       file outside the repository and the folders of the package, and the version of an update package.
    2. The release check of tools/release-check, on a new Editorless build of NetRumble's release profile: the code
       (checks a to c) and the build (checks d and e). No development feature may be in the release build.
    3. makepkg genmap: the layout of the player folder.
    4. The layout filter: it removes each file group whose source folder must not ship, as Unity's GDK tools do. Then it
       lists every file of the layout, with its path in the package, in content-files.txt.
    5. The package file check of tools/release-check: each file must be on the allow list, and no file may break a deny
       rule of release-rules.json.
    6. Only for an update package (-UpdateVersion): the tool copies each file of the layout into the folder "content" and
       raises Identity/@Version in that copy of MicrosoftGame.config. No other byte changes, and the build folder stays
       as the build made it. The next steps pack the copy.
    7. makepkg validate, with the same options as pack.
    8. makepkg pack /pc, with the stable key (/lk), the test key (/lt) or no key option, the IL2CPP symbol folder, and
       the newest Submission Validator, which makepkg downloads into a folder outside the content.
    9. The validator log: its result must be Success, with no failure.
    10. The package manifest: each file of the content and of the package with its SHA-256, the commit, the version of
        the package, the tool versions and the validator's result.

    The tool never prints the path of the key file, and it writes no path into the package manifest.
    Exit codes: 0 = the package is made, and the validator says Success; 1 = a check or a makepkg step failed;
    2 = configuration or environment error.
    Works in Windows PowerShell 5.1 and PowerShell 7.

.PARAMETER BuildFolder
    The output folder of the release build method: it holds release-build.json and the folder "player".

.PARAMETER OutputFolder
    A new or empty folder for the layout, the validator, the package and the package manifest. It must be outside the build
    folder. The package that Partner Center takes is in its folder "package".

.PARAMETER KeyFile
    The stable key, an LEKB file from "makepkg genkey", for a package that goes to Partner Center. Keep it outside the
    repository, the build folder and the output folder.

.PARAMETER TestKey
    Make a test-key package (/lt), which can be installed on this PC for a smoke run, in place of a stable-key package.
    Without -KeyFile or -TestKey, makepkg gets no key option and uses its default encryption, a well-known test key.

.PARAMETER MakePkg
    The path of makepkg.exe. The default is the bin folder of the GDK that the registry names, as Unity's GDK tools use.

.PARAMETER GdkEdition
    Package a build of another GDK edition than the validated one, on purpose: the edition that the build used. The
    validated edition is the edition of Assets/Plugins/GDK/GdkEdition.json in the commit. With this option, that file may
    be the only change of the working trees of the build and of this repository (docs/building.md, "The GDK edition").

.PARAMETER UnityDataDir
    The Editor\Data folder of the Unity install for the Editorless build of the release check. The default is the Unity
    Hub folder of the project's Unity version.

.PARAMETER UpdateVersion
    Make an update package of the same build for a test, such as test case 003-16: the version of the package, four
    numbers from 0 to 65535 with a last number of 0, higher than the version of the build. Not with -KeyFile: a package
    for Partner Center takes its version from its release build.

.EXAMPLE
    powershell -File tools/package/New-PcPackage.ps1 -BuildFolder D:\nr\release-1 -OutputFolder D:\nr\package-1

.EXAMPLE
    powershell -File tools/package/New-PcPackage.ps1 -BuildFolder D:\nr\release-1 -OutputFolder D:\nr\package-1 -TestKey

.EXAMPLE
    powershell -File tools/package/New-PcPackage.ps1 -BuildFolder D:\nr\release-1 -OutputFolder D:\nr\package-1-update -TestKey -UpdateVersion 1.0.1.0
#>
[CmdletBinding(DefaultParameterSetName = 'DefaultKey', PositionalBinding = $false)]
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

    [string]$UpdateVersion = ''
)

Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

# The constants and the steps that the PC and the console package tools share.
. (Join-Path $PSScriptRoot 'PackageSteps.ps1')

$BuildManifestName = 'release-build.json'
$BuildManifestKind = 'NetRumble release build'
# The schema version of the build manifest (NetRumble.Editor.Build.ReleaseBuildManifest.SchemaVersion). Change both together.
$BuildManifestSchema = 4
$PackageManifestName = 'package-manifest.json'
$PackageManifestKind = 'NetRumble PC package'
$PackageManifestSchema = 3
$UpdateContentName = 'content'
$GameConfigName = 'MicrosoftGame.config'

# The IL2CPP folder of the player that holds the symbols of the package. Its name holds DontShipItWithYourGame.
$SymbolFolderSuffix = '_BackUpThisFolder_ButDontShipItWithYourGame'

# The fields of the build manifest that the package manifest copies.
$CopiedBuildFields = @('unityVersion', 'gdkToolsVersion', 'gdkEdition', 'gdkEditionValidated', 'buildGuid', 'identityName', 'identityVersion', 'executable')

function Read-BuildManifest([string]$Path, [System.Collections.Generic.List[string]]$Problems) {
    try {
        $manifest = [System.IO.File]::ReadAllText($Path) | ConvertFrom-Json
    }
    catch {
        $Problems.Add("The build folder has no readable $BuildManifestName. Only a release build that succeeded writes it.")
        return $null
    }

    $required = @('schemaVersion', 'kind', 'commit', 'workingTreeClean', 'workingTreeChanges', 'gdkLibraries', 'playerFolder') + $CopiedBuildFields
    foreach ($field in $required) {
        if ($null -eq $manifest.PSObject.Properties[$field]) {
            $Problems.Add("$BuildManifestName has no field $field.")
        }
    }
    if ($Problems.Count -gt 0) {
        return $null
    }
    if ($manifest.kind -ne $BuildManifestKind -or $manifest.schemaVersion -ne $BuildManifestSchema) {
        $Problems.Add("$BuildManifestName is not the manifest of a NetRumble release build with schema version $BuildManifestSchema.")
        return $null
    }
    return $manifest
}

# The four numbers of a package version, or $null when the text is not one. Each number is from 0 to 65535 and has no sign,
# space or leading zero, as NetRumble.Editor.Build.ReleaseGameConfig checks the version of a release build.
function ConvertTo-PackageVersion([string]$Text) {
    $parts = $Text.Split('.')
    if ($parts.Count -ne 4) {
        return $null
    }
    $numbers = New-Object 'int[]' 4
    for ($index = 0; $index -lt 4; $index++) {
        if ($parts[$index] -notmatch '\A(?:0|[1-9][0-9]{0,4})\z') {
            return $null
        }
        $numbers[$index] = [int]$parts[$index]
        if ($numbers[$index] -gt 65535) {
            return $null
        }
    }
    return , $numbers
}

# Below 0 when the left version is lower, 0 when the two are the same, above 0 when the left version is higher. The tool
# compares the numbers one by one, from the first one.
function Compare-PackageVersion([int[]]$Left, [int[]]$Right) {
    for ($index = 0; $index -lt 4; $index++) {
        if ($Left[$index] -ne $Right[$index]) {
            return $Left[$index] - $Right[$index]
        }
    }
    return 0
}

# The version of an update package: a version of a PC package, higher than the version of the build, and only in a test-key
# package, because a package for Partner Center takes its version from its release build (release record, section 8). A text
# that is not a version is not printed back.
function Test-UpdateVersion([string]$Version, [string]$BuildVersion, [bool]$StableKey, [System.Collections.Generic.List[string]]$Problems) {
    $update = ConvertTo-PackageVersion $Version
    $build = ConvertTo-PackageVersion $BuildVersion
    if ($null -eq $update) {
        $Problems.Add('-UpdateVersion is not a package version. It needs four numbers from 0 to 65535, such as 1.0.1.0.')
    }
    elseif ($update[3] -ne 0) {
        $Problems.Add("-UpdateVersion $Version ends with $($update[3]). The last number of the version of a PC package is 0.")
    }
    elseif ($null -eq $build) {
        $Problems.Add("The identityVersion of $BuildManifestName is not a package version, so the tool cannot compare -UpdateVersion with it.")
    }
    elseif ((Compare-PackageVersion $update $build) -le 0) {
        $Problems.Add("-UpdateVersion $Version is not higher than the version of the build, $BuildVersion. An update package needs a higher version.")
    }
    if ($StableKey) {
        $Problems.Add('-UpdateVersion makes a test package of the same build, so it does not take -KeyFile. A package for Partner Center takes its version from its release build.')
    }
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
    if (-not (Test-PlainName "$($manifest.playerFolder)") -or -not (Test-PlainName $executable) -or -not $executable.EndsWith('.exe', [StringComparison]::OrdinalIgnoreCase)) {
        $Problems.Add("$BuildManifestName names a player folder or an executable that is not a plain name.")
        return $null
    }

    $Paths.Player = Join-Path $Paths.Build $manifest.playerFolder
    $Paths.Symbols = Join-Path $Paths.Player ([System.IO.Path]::GetFileNameWithoutExtension($executable) + $SymbolFolderSuffix)
    foreach ($file in @($executable, $GameConfigName)) {
        if (-not [System.IO.File]::Exists((Join-Path $Paths.Player $file))) {
            $Problems.Add("The player folder has no $file.")
        }
    }
    if (-not [System.IO.Directory]::Exists($Paths.Symbols)) {
        $Problems.Add("The player folder has no IL2CPP folder $([System.IO.Path]::GetFileName($Paths.Symbols)), which holds the symbols of the package.")
    }

    # A build of another edition on purpose may change GdkEdition.json, and nothing else.
    $allowedChange = if (Test-GdkEdition $manifest $GdkEdition $Problems) { $GdkEditionFile } else { '' }
    Test-RepositoryCommit "$($manifest.commit)" $Problems $allowedChange
    if (-not $manifest.workingTreeClean -and -not (Test-OnlyChange @($manifest.workingTreeChanges) $allowedChange)) {
        $Problems.Add("The release build ran in a working tree with changes that no commit has: $(@($manifest.workingTreeChanges) -join ', '). Build again from a clean working tree.")
    }

    Test-OutputFolder $Paths $Problems
    Test-KeyFile $Paths $Problems
    Test-PackageTools $Paths $Problems
    return $manifest
}

# The path of a file or folder in the player folder, from the player folder. The player folder itself gives an empty text.
function Get-PlayerRelativePath([string]$Path, [string]$PlayerFolder) {
    return $Path.Substring($PlayerFolder.Length).TrimStart('\', '/')
}

# Copies each file of the layout into the content folder of an update package, at the same path from the player folder, and
# makes each source folder of the layout there, so the layout packs the copy. It returns the files of the layout with their
# copies as the sources. A layout whose sources are outside the player folder cannot pack a copy, so it is a problem.
function Copy-UpdateContent([string]$LayoutPath, $ContentFiles, [string]$PlayerFolder, [string]$ContentFolder, [System.Collections.Generic.List[string]]$Problems) {
    $layout = Read-XmlText ([System.IO.File]::ReadAllText($LayoutPath))
    foreach ($group in @($layout.SelectNodes('//*[local-name()="FileGroup"]'))) {
        $folder = Resolve-SourceFolder $group.GetAttribute('SourcePath') $PlayerFolder
        if ($folder -eq '' -or -not (Test-Inside $folder $PlayerFolder)) {
            $Problems.Add("The layout has a file group whose source folder is outside the player folder, so an update package cannot pack a copy of it: $($group.GetAttribute('SourcePath'))")
            continue
        }
        [void][System.IO.Directory]::CreateDirectory([System.IO.Path]::Combine($ContentFolder, (Get-PlayerRelativePath $folder $PlayerFolder)))
    }
    if ($Problems.Count -gt 0) {
        return , @()
    }

    $copies = foreach ($file in $ContentFiles) {
        $copy = [System.IO.Path]::Combine($ContentFolder, (Get-PlayerRelativePath $file.Source $PlayerFolder))
        [System.IO.File]::Copy($file.Source, $copy, $false)
        [pscustomobject]@{ Path = $file.Path; Source = $copy }
    }
    return , @($copies)
}

# The text of a game configuration with Identity/@Version raised from the version of the build to the version of the update,
# and no other character changed: it replaces only the value of that attribute, then compares the two documents. It returns
# $null and adds a problem when a check fails. The problems never quote the text, because it holds the identity values of
# the game.
function ConvertTo-RaisedGameConfig([string]$Text, [string]$BuildVersion, [string]$Version, [System.Collections.Generic.List[string]]$Problems) {
    $before = Read-XmlText $Text
    $identities = Get-IdentityElements $before
    if ($identities.Count -ne 1 -or $identities[0].GetAttribute('Version') -cne $BuildVersion) {
        $Problems.Add("$GameConfigName of the build does not have one Identity element with the version of the build manifest, $BuildVersion.")
        return $null
    }

    # The Version attribute of the start tag of Identity. The space before the name keeps names that end with Version out.
    $found = @([regex]::Matches($Text, '<Identity\b[^>]*?\sVersion\s*=\s*(["''])(?<value>[^"'']*)\1'))
    if ($found.Count -ne 1) {
        $Problems.Add("The text of $GameConfigName does not have exactly one Version attribute in an Identity start tag.")
        return $null
    }
    $value = $found[0].Groups['value']
    $changed = $Text.Substring(0, $value.Index) + $Version + $Text.Substring($value.Index + $value.Length)

    $after = Read-XmlText $changed
    $identities[0].SetAttribute('Version', $Version)
    if ((Get-IdentityElements $after).Count -ne 1 -or $after.OuterXml -cne $before.OuterXml) {
        $Problems.Add("The change of the version would change more of $GameConfigName than Identity/@Version, so the tool does not change it.")
        return $null
    }
    return $changed
}

# Raises Identity/@Version in the copy of the game configuration, and keeps every other byte of the file, its byte order mark
# included. When a check fails, the file stays as it was.
function Set-GameConfigVersion([string]$Path, [string]$BuildVersion, [string]$Version, [System.Collections.Generic.List[string]]$Problems) {
    $bytes = [System.IO.File]::ReadAllBytes($Path)
    $bom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
    $start = $(if ($bom) { 3 } else { 0 })
    $encoding = New-Object System.Text.UTF8Encoding($false, $true)
    try {
        $text = $encoding.GetString($bytes, $start, $bytes.Length - $start)
    }
    catch [System.Text.DecoderFallbackException] {
        $Problems.Add("$GameConfigName of the build is not UTF-8 text, so the tool does not change its version.")
        return
    }

    $changed = ConvertTo-RaisedGameConfig $text $BuildVersion $Version $Problems
    if ($null -eq $changed) {
        return
    }
    $output = New-Object System.IO.MemoryStream
    if ($bom) {
        $output.Write($bytes, 0, 3)
    }
    $body = $encoding.GetBytes($changed)
    $output.Write($body, 0, $body.Length)
    [System.IO.File]::WriteAllBytes($Path, $output.ToArray())
}

function Write-PackageManifest($Paths, $BuildManifest, $Validator, $Removed, $ContentFiles, [string]$Encryption) {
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
    $packedGameConfig = Join-Path $Paths.Packed $GameConfigName

    $manifest = [ordered]@{
        schemaVersion = $PackageManifestSchema
        kind = $PackageManifestKind
        createdUtc = (Get-Date).ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", [System.Globalization.CultureInfo]::InvariantCulture)
        commit = $BuildManifest.commit
        packageVersion = Read-GameConfigVersion $packedGameConfig
        gameConfigSha256 = [ordered]@{
            built = Get-Sha256 (Join-Path $Paths.Player $GameConfigName)
            packed = Get-Sha256 $packedGameConfig
        }
        encryption = $Encryption
        makepkgVersion = Get-FileVersion $Paths.MakePkg
        validator = [ordered]@{
            log = $Validator.Log
            result = $Validator.Result
            failures = $Validator.Failures
            warnings = $Validator.Warnings
            engineVersion = $Validator.EngineVersion
            dllVersion = Get-FileVersion (Join-Path $Paths.Validator $ValidatorDll)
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
        Player = ''
        Symbols = ''
        Layout = ''
        Validator = ''
        Validate = ''
        Package = ''
        Content = ''
        Packed = ''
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

    Write-Step 'Input checks'
    $problems = New-Object System.Collections.Generic.List[string]
    $build = Test-Inputs $paths $problems
    if ($null -ne $build -and $UpdateVersion -ne '') {
        Test-UpdateVersion $UpdateVersion "$($build.identityVersion)" ($paths.Key -ne '') $problems
    }
    if ($problems.Count -gt 0) {
        Write-Problems $problems
        return $ExitError
    }
    Write-Host "  The build of commit $($build.commit), $($build.identityName) $($build.identityVersion), passes the input checks."
    if ($UpdateVersion -ne '') {
        Write-Host "  The package is an update of the same build, with the version $UpdateVersion."
    }

    $paths.Layout = Join-Path $paths.Output 'layout.xml'
    $paths.Validator = Join-Path $paths.Output 'validator'
    $paths.Validate = Join-Path $paths.Output 'validate'
    $paths.Package = Join-Path $paths.Output 'package'
    $paths.Packed = $paths.Player
    foreach ($folder in @($paths.Output, $paths.Validator, $paths.Validate, $paths.Package)) {
        [void][System.IO.Directory]::CreateDirectory($folder)
    }

    Write-Step 'Release check of the code and of the build'
    $releaseExit = Invoke-ReleaseChecks $paths -UnityDataDir $UnityDataDir
    if ($releaseExit -ne $ExitPass) {
        Write-Host '  The release check did not pass, so nothing is packed.'
        return $releaseExit
    }

    Write-Step 'Layout'
    if ((Invoke-MakePkg $paths.MakePkg @('genmap', '/f', $paths.Layout, '/d', $paths.Player) '') -ne 0) {
        Write-Host '  makepkg genmap failed.'
        return $ExitCheckFailed
    }
    $removed = Remove-DoNotShipGroups $paths.Layout
    Write-Host "  The layout drops $($removed.Count) file groups that must not ship."
    $contentFiles = Get-LayoutFiles $paths.Layout $paths.Player $problems
    if ($problems.Count -gt 0) {
        Write-Problems $problems
        return $ExitCheckFailed
    }
    $list = [string[]]@($contentFiles | ForEach-Object { $_.Path })
    [System.IO.File]::WriteAllLines((Join-Path $paths.Output $ContentListName), $list, (New-Object System.Text.UTF8Encoding $false))
    Write-Host "  The layout maps $($list.Count) files. $ContentListName lists them."

    Write-Step 'Package file check'
    $checkExit = Invoke-ReleaseCheck @{ Command = 'files'; List = (Join-Path $paths.Output $ContentListName) }
    if ($checkExit -ne 0) {
        Write-Host '  The package file check did not pass, so nothing is packed.'
        return Get-FailureExit $checkExit
    }

    if ($UpdateVersion -ne '') {
        Write-Step 'Update content'
        $paths.Content = Join-Path $paths.Output $UpdateContentName
        $contentFiles = Copy-UpdateContent $paths.Layout $contentFiles $paths.Player $paths.Content $problems
        if ($problems.Count -eq 0) {
            Set-GameConfigVersion (Join-Path $paths.Content $GameConfigName) "$($build.identityVersion)" $UpdateVersion $problems
        }
        if ($problems.Count -gt 0) {
            Write-Problems $problems
            Write-Host '  The update content is not ready, so nothing is packed.'
            return $ExitCheckFailed
        }
        $paths.Packed = $paths.Content
        Write-Host "  The folder ""$UpdateContentName"" holds a copy of the $($contentFiles.Count) files. In its $GameConfigName, only Identity/@Version changed: from $($build.identityVersion) to $UpdateVersion."
    }

    # makepkg loads the validator from a folder outside the content. The GDK's copy is the fallback when the download of
    # the newest one fails, as in Unity's GDK tools.
    $installedValidator = Join-Path (Split-Path -Parent $paths.MakePkg) $ValidatorDll
    if ([System.IO.File]::Exists($installedValidator)) {
        Copy-Item -LiteralPath $installedValidator -Destination $paths.Validator
    }
    $keyArguments = @()
    $encryption = 'default key (no key option)'
    if ($TestKey) {
        $keyArguments = @('/lt')
        $encryption = 'test key (/lt)'
    }
    elseif ($paths.Key -ne '') {
        $keyArguments = @('/lk', $paths.Key)
        $encryption = 'stable key (/lk)'
    }
    $sharedArguments = @('/pc') + $keyArguments + @('/symbolpaths', $paths.Symbols, '/updatesubval', '/validationpath', $paths.Validator, '/validationcritical', '/loggable')

    Write-Step 'Validate'
    if ((Invoke-MakePkg $paths.MakePkg (@('validate', '/f', $paths.Layout, '/d', $paths.Packed, '/pd', $paths.Validate) + $sharedArguments) $paths.Key) -ne 0) {
        Write-Host '  makepkg validate failed. Its log is in the folder "validate".'
        return $ExitCheckFailed
    }

    Write-Step 'Pack'
    $packExit = Invoke-MakePkg $paths.MakePkg (@('pack', '/f', $paths.Layout, '/d', $paths.Packed, '/pd', $paths.Package) + $sharedArguments) $paths.Key

    Write-Step 'Validator log and package manifest'
    $validator = Read-ValidatorLog $paths.Package @($paths.Player, $paths.Output)
    Write-PackageManifest $paths $build $validator $removed $contentFiles $encryption
    Write-Host "  Validator: $($validator.Result), $($validator.Failures) failures, $($validator.Warnings) warnings, engine $($validator.EngineVersion)."
    foreach ($text in $validator.FailureTexts) {
        Write-Host "  failure: $text"
    }
    Write-Host "  $PackageManifestName records the content, the package files and the result."

    if ($packExit -ne 0 -or $validator.Result -ne 'Success' -or $validator.Failures -ne 0) {
        Write-Host "  The package failed (makepkg pack exit code $packExit). Do not upload it."
        return $ExitCheckFailed
    }
    if ($UpdateVersion -ne '') {
        Write-Host '  The package passed. It is a test-key update of the same build, for a test on a PC, and it never goes to Partner Center.'
        return $ExitPass
    }
    Write-Host '  The package passed. The folder "package" holds what Partner Center takes.'
    return $ExitPass
}

try {
    exit (Invoke-Package)
}
catch {
    Write-Host "Tool error: $($_.Exception.GetType().Name): $($_.Exception.Message)"
    exit $ExitError
}
