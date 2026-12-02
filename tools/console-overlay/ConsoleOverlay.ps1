<#
.SYNOPSIS
Shared steps of the console overlay: the definition, the check of the package files, the console manifest, the
comparison of package locks and the overlay state.

.DESCRIPTION
Enable-ConsoleOverlay.ps1, Disable-ConsoleOverlay.ps1 and Save-ConsoleOverlayLock.ps1 dot-source this file, so that the
rules of the overlay have one home. tools/package/New-ConsolePackage.ps1 dot-sources it too, for the rule of the changes of
a console build (Get-ConsoleNonOverlayChanges) and for the state of the overlay. The functions that start with Get-Console,
ConvertTo- and Compare- read no file and change nothing. tools/console-overlay/README.md explains the overlay and the rule.
Works in Windows PowerShell 5.1 and PowerShell 7.
#>

. (Join-Path $PSScriptRoot '..\shared\SdkPin.ps1')

$OverlayTool = 'tools/console-overlay'
# The console Editor adds a block for each console target to the .meta file of each texture with platform settings, and the textures
# of NetRumble are PNG files (README, step 6). A wildcard of -like, from the root of the repository.
$OverlayEditorChange = 'Assets/*.png.meta'
# The overlay keeps its state under the project's out folder, which Git ignores (.gitignore).
$OverlayStateRelative = 'out\console-overlay'
$OverlayStateFileName = 'state.json'
$OverlayBackupFolderName = 'shared'
$OverlayPackageFolderName = 'packages'
# The shared files that the overlay changes or that the console Editor rewrites, relative to the project root.
$OverlaySharedFiles = @('Packages\manifest.json', 'Packages\packages-lock.json', 'ProjectSettings\ProjectVersion.txt')
$OverlayManifestRelative = 'Packages\manifest.json'
$OverlayLockRelative = 'Packages\packages-lock.json'
# The path from the project's Packages folder to the copies of the package files, as a file: dependency names it.
$OverlayPackageReferenceFolder = '../out/console-overlay/packages'
$OverlayEditionPattern = '^[0-9]{6}$'
$OverlaySha256Pattern = '^[0-9a-f]{64}$'
$OverlayPackageNamePattern = '^[a-z0-9][a-z0-9._-]{0,213}$'
$OverlayFileNamePattern = '^[A-Za-z0-9][A-Za-z0-9._-]{0,200}\.tgz$'

$ExitDone = 0
$ExitCheckFailed = 1
$ExitConfiguration = 2
$ExitLockDiffers = 3

$ConsoleTraceabilityRecordFieldGroups = [ordered]@{
    required = @('schemaVersion', 'workingTreeChanges', 'workingTreeClean')
    guarded = @('gitInfoExcludeHasEntries', 'gitInfoExcludeRead', 'resolvedPackages', 'commit')
    sdkPinned = @('playFabSdk')
}

function Get-OverlayDefaultDefinition {
    return Join-Path $PSScriptRoot 'netrumble-console-overlay.json'
}

function Get-OverlayDefaultProjectRoot {
    return [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
}

function Read-ConsoleOverlay([string]$DefinitionPath) {
    $definition = Get-Content -LiteralPath $DefinitionPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $problems = New-Object System.Collections.Generic.List[string]
    foreach ($field in @('project', 'unityEditor', 'packages', 'lockRecord', 'gdkEditionOverride')) {
        if ($null -eq $definition.PSObject.Properties[$field]) {
            $problems.Add("The definition has no field $field.")
        }
    }
    if ($problems.Count -gt 0) {
        throw ($problems -join ' ')
    }
    foreach ($package in @($definition.packages)) {
        if ([string]$package.name -notmatch $OverlayPackageNamePattern) { $problems.Add('A package of the definition has a name that is not a Unity package name.') }
        if ([string]$package.file -notmatch $OverlayFileNamePattern) { $problems.Add("The package $($package.name) names no .tgz file.") }
        if ([string]$package.sha256 -notmatch $OverlaySha256Pattern) { $problems.Add("The package $($package.name) has no lowercase SHA-256.") }
    }
    if ([string]$definition.lockRecord -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]*\.json$') { $problems.Add('The lock record is not a file name of this folder.') }
    $override = $definition.gdkEditionOverride
    if ([string]$override.moduleEdition -notmatch $OverlayEditionPattern) {
        $problems.Add('The GDK edition override needs the moduleEdition of the console modules, six digits.')
    }
    $files = @($override.files)
    if ($files.Count -eq 0 -or @($files | Where-Object { [string]$_ -notmatch '^ProjectSettings/gdk_edition_[A-Za-z]+$' }).Count -gt 0) {
        $problems.Add('The files of the GDK edition override must each name a file of a console module, such as ProjectSettings/gdk_edition_GameCoreScarlett.')
    }
    if ($problems.Count -gt 0) {
        throw ($problems -join ' ')
    }
    return $definition
}

function Get-OverlayStateFolder([string]$ProjectRoot) {
    return Join-Path $ProjectRoot $OverlayStateRelative
}

function Read-OverlayState([string]$ProjectRoot) {
    $path = Join-Path (Get-OverlayStateFolder $ProjectRoot) $OverlayStateFileName
    try {
        $text = [System.IO.File]::ReadAllText($path)
    }
    catch [System.IO.FileNotFoundException] {
        return $null
    }
    catch [System.IO.DirectoryNotFoundException] {
        return $null
    }
    $state = $text | ConvertFrom-Json
    if ($state.tool -ne $OverlayTool) {
        throw "$path was not written by $OverlayTool."
    }
    return $state
}

# True when a Unity Editor has the project open: the Editor holds Temp\UnityLockfile while it runs.
function Test-UnityProjectOpen([string]$ProjectRoot) {
    $lockFile = Join-Path $ProjectRoot 'Temp\UnityLockfile'
    try {
        $stream = [System.IO.File]::Open($lockFile, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
        $stream.Dispose()
        return $false
    }
    catch [System.IO.FileNotFoundException] {
        return $false
    }
    catch [System.IO.DirectoryNotFoundException] {
        return $false
    }
    catch [System.IO.IOException] {
        return $true
    }
}

function Get-OverlayFileSha256([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function ConvertTo-JsonString([string]$Text) {
    $builder = New-Object System.Text.StringBuilder
    [void]$builder.Append('"')
    foreach ($c in $Text.ToCharArray()) {
        switch ($c) {
            '"' { [void]$builder.Append('\"') }
            '\' { [void]$builder.Append('\\') }
            default {
                if ([int]$c -lt 32) { [void]$builder.Append(('\u{0:x4}' -f [int]$c)) } else { [void]$builder.Append($c) }
            }
        }
    }
    [void]$builder.Append('"')
    return $builder.ToString()
}

# The manifest text in Unity's own form: two spaces of indent, the dependencies in ordinal order, LF line ends.
function ConvertTo-ManifestText([System.Collections.IDictionary]$Dependencies) {
    [string[]]$names = @($Dependencies.Keys)
    [System.Array]::Sort($names, [System.StringComparer]::Ordinal)
    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add('{')
    $lines.Add('  "dependencies": {')
    for ($i = 0; $i -lt $names.Count; $i++) {
        $comma = if ($i -lt $names.Count - 1) { ',' } else { '' }
        $lines.Add('    ' + (ConvertTo-JsonString $names[$i]) + ': ' + (ConvertTo-JsonString ([string]$Dependencies[$names[$i]])) + $comma)
    }
    $lines.Add('  }')
    $lines.Add('}')
    return ($lines -join "`n") + "`n"
}

# The console manifest: the shared dependencies and one local tarball dependency for each console package.
function Get-ConsoleManifestText([string]$SharedManifestText, [object[]]$Packages) {
    $manifest = $SharedManifestText | ConvertFrom-Json
    [string[]]$topLevel = @($manifest.PSObject.Properties | ForEach-Object { $_.Name })
    if ($topLevel.Count -ne 1 -or $topLevel[0] -ne 'dependencies') {
        throw 'The shared manifest holds more than "dependencies". The overlay knows only that form, so it changes nothing.'
    }
    $dependencies = New-Object System.Collections.Specialized.OrderedDictionary
    foreach ($property in $manifest.dependencies.PSObject.Properties) {
        $dependencies[$property.Name] = [string]$property.Value
    }
    foreach ($package in $packages) {
        if ($dependencies.Contains([string]$package.name)) {
            throw "The shared manifest already names $($package.name). Console packages never go into the shared manifest."
        }
        $dependencies[[string]$package.name] = "file:$OverlayPackageReferenceFolder/$($package.file)"
    }
    return ConvertTo-ManifestText $dependencies
}

# The differences between two package locks, one line for each package that differs. Empty when they are the same.
function Compare-PackageLock([string]$RecordText, [string]$ProjectText) {
    $record = ($RecordText | ConvertFrom-Json).dependencies
    $project = ($ProjectText | ConvertFrom-Json).dependencies
    $names = New-Object 'System.Collections.Generic.SortedSet[string]' ([System.StringComparer]::Ordinal)
    foreach ($property in $record.PSObject.Properties) { [void]$names.Add($property.Name) }
    foreach ($property in $project.PSObject.Properties) { [void]$names.Add($property.Name) }
    $differences = New-Object System.Collections.Generic.List[string]
    foreach ($name in $names) {
        $inRecord = $record.PSObject.Properties[$name]
        $inProject = $project.PSObject.Properties[$name]
        if ($null -eq $inProject) {
            $differences.Add("$name is in the lock record, but Unity did not resolve it.")
        }
        elseif ($null -eq $inRecord) {
            $differences.Add("$name ($($inProject.Value.version)) is in the project's lock, but not in the lock record.")
        }
        elseif (($inRecord.Value | ConvertTo-Json -Compress -Depth 6) -ne ($inProject.Value | ConvertTo-Json -Compress -Depth 6)) {
            $differences.Add("$name differs: the lock record has $($inRecord.Value.version), the project's lock has $($inProject.Value.version).")
        }
    }
    return [string[]]$differences.ToArray()
}

# The rule of the changes of a console build: the changed paths that are not changes of the console overlay. A
# console build never has a clean working tree, so it lists the paths that Git gave as changed or new, from the root of the
# repository with "/" (workingTreeChanges of the record of the console development build and of the manifest of the console
# release build). A path is the overlay's when it is a shared file that the overlay changes, a GDK edition override file of
# the definition, or the .meta file of a PNG texture under Assets, where the console Editor adds its console blocks. Both
# tests ignore case, as -contains and -like do. The changes are the overlay's only when the result is empty. Each tool that
# judges the changes of a console build calls this function, so the rule has one home.
function Get-ConsoleNonOverlayChanges($Definition, [string[]]$ChangedPaths) {
    $owned = @((@($OverlaySharedFiles) + @($Definition.gdkEditionOverride.files)) | ForEach-Object { "$_".Replace('\', '/') })
    $other = @(foreach ($path in @($ChangedPaths)) {
            $text = "$path"
            if (-not ($owned -contains $text) -and -not ($text -like $OverlayEditorChange)) {
                $text
            }
        })
    return [string[]]$other
}

function Get-ConsoleTraceabilityRecordField($Record, [string]$Name) {
    if ($null -eq $Record) { return @{ exists = $false; value = $null } }
    if ($Record -is [System.Collections.IDictionary]) {
        if ($Record.Contains($Name)) { return @{ exists = $true; value = $Record[$Name] } }
    }
    else {
        $property = $Record.PSObject.Properties[$Name]
        if ($null -ne $property) { return @{ exists = $true; value = $property.Value } }
    }
    return @{ exists = $false; value = $null }
}

# Build the shared traceability view without reading a missing record field.
function New-ConsoleBuildTraceabilityRecord($Record) {
    $fields = @($ConsoleTraceabilityRecordFieldGroups.required) + @($ConsoleTraceabilityRecordFieldGroups.guarded) + @($ConsoleTraceabilityRecordFieldGroups.sdkPinned)
    $values = [ordered]@{}
    foreach ($field in $fields) {
        $entry = Get-ConsoleTraceabilityRecordField $Record ([string]$field)
        if ($entry.exists) { $values[[string]$field] = $entry.value }
    }
    return [pscustomobject]$values
}

# New console records need clean Git evidence and the package sources Unity resolved. Older records keep the path-only rule.
# Development records of schema 5 and release manifests of schema 3 also need the PlayFab SDK that the build commit accepts.
function Get-ConsoleBuildTraceabilityProblems($Definition, $Record, [string]$RepoRoot, [bool]$ReleaseManifest = $false) {
    $problems = New-Object System.Collections.Generic.List[string]
    if ($null -eq $Record) {
        $problems.Add('The console build has no traceability record.')
        return [string[]]$problems.ToArray()
    }
    $schemaField = Get-ConsoleTraceabilityRecordField $Record 'schemaVersion'
    if (-not $schemaField.exists -or ($schemaField.value -isnot [int] -and $schemaField.value -isnot [long])) {
        $problems.Add('The console build has no valid schema version.')
        return [string[]]$problems.ToArray()
    }

    $schemaVersion = [int]$schemaField.value
    # Development record schema 4 is the base record, without the console fields.
    $guardedSchema = ($ReleaseManifest -and $schemaVersion -ge 2) -or (-not $ReleaseManifest -and $schemaVersion -in @(3, 5))
    $sdkPinnedSchema = ($ReleaseManifest -and $schemaVersion -ge 3) -or (-not $ReleaseManifest -and $schemaVersion -ge 5)
    $requiredFields = @($ConsoleTraceabilityRecordFieldGroups.required)
    if ($guardedSchema) { $requiredFields += @($ConsoleTraceabilityRecordFieldGroups.guarded) }
    if ($sdkPinnedSchema) { $requiredFields += @($ConsoleTraceabilityRecordFieldGroups.sdkPinned) }
    $missingFields = @($requiredFields | Where-Object { -not (Get-ConsoleTraceabilityRecordField $Record ([string]$_)).exists })
    foreach ($field in $missingFields) { $problems.Add("The console build is missing required traceability field $field.") }
    if ($missingFields.Count -gt 0) { return [string[]]$problems.ToArray() }

    $changedPaths = $Record.workingTreeChanges
    if ($changedPaths -isnot [array] -or @($changedPaths | Where-Object { $_ -isnot [string] }).Count -gt 0) {
        $problems.Add('The console build has no valid changed-path list.')
    }
    else {
        foreach ($path in @(Get-ConsoleNonOverlayChanges $Definition $changedPaths)) {
            $problems.Add("The console build lists a change outside the overlay: $path.")
        }
        if ($Record.workingTreeClean -eq $false -and $changedPaths.Count -eq 0) {
            $problems.Add('The console build has no changed paths although its working tree was not clean.')
        }
        if ($Record.workingTreeClean -eq $true -and $changedPaths.Count -ne 0) {
            $problems.Add('The console build lists changed paths although its working tree was clean.')
        }
    }
    if (-not $guardedSchema) { return [string[]]$problems.ToArray() }

    if ($Record.gitInfoExcludeRead -ne $true) {
        $problems.Add('The console build could not read .git/info/exclude, so its changed paths are not traceable.')
    }
    elseif ($Record.gitInfoExcludeHasEntries -ne $false) {
        $problems.Add('The console build used .git/info/exclude entries, so its changed paths are not traceable.')
    }
    $packages = $Record.resolvedPackages
    if ($packages -isnot [array]) {
        $problems.Add('The console build has no resolved package list.')
        return [string[]]$problems.ToArray()
    }

    $playFabSdkFound = $false
    $packageNames = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    foreach ($package in $packages) {
        if ($package -isnot [System.Management.Automation.PSCustomObject]) {
            $problems.Add('The console build has an invalid resolved package entry.')
            continue
        }
        $names = @($package.PSObject.Properties | ForEach-Object { $_.Name })
        if ($names.Count -ne 4 -or @(@('name', 'source', 'version', 'path') | Where-Object { $names -cnotcontains $_ }).Count -gt 0 -or
            $package.name -isnot [string] -or $package.source -isnot [string] -or $package.version -isnot [string] -or $package.path -isnot [string] -or
            $package.name -cnotmatch '^[a-z0-9][a-z0-9._-]{0,214}$' -or $package.source -cnotin @('BuiltIn', 'Embedded', 'Local', 'LocalTarball', 'Registry', 'Git', 'Unknown') -or
            $package.version.Length -eq 0) {
            $problems.Add('The console build has an invalid resolved package entry.')
            continue
        }

        $name = $package.name
        $source = $package.source
        $path = $package.path
        [void]$packageNames.Add($name)
        if (($source -ceq 'Embedded' -or $source -ceq 'Local' -or $source -ceq 'LocalTarball') -and
            (-not (Test-RepositoryPackagePath $path))) {
            $problems.Add('A resolved Local, LocalTarball or Embedded package has no repository-relative path.')
            continue
        }
        if ($source -cnotin @('Embedded', 'Local', 'LocalTarball') -and $path.Length -gt 0) {
            $problems.Add('A resolved package source has an unexpected path.')
            continue
        }
        if ($name -ceq 'microsoft.playfab.sdk') {
            $playFabSdkFound = $true
            if ($sdkPinnedSchema) {
                if ($source -cne 'Embedded' -or $path -cne $SdkCopyPath) {
                    $problems.Add("The resolved microsoft.playfab.sdk package is not the copy in $SdkCopyPath.")
                }
            }
            elseif ($source -cne 'Local' -or $path -cne 'Packages/microsoft.playfab.sdk') {
                $problems.Add('The resolved microsoft.playfab.sdk package is not Local at Packages/microsoft.playfab.sdk.')
            }
        }

        if ($source -ceq 'Embedded' -and -not (Test-RepositoryPathTrackedAtCommit $RepoRoot ([string]$Record.commit) $path)) {
            $problems.Add('A resolved Embedded package is not tracked at the build commit.')
        }
        if ($source -ceq 'LocalTarball') {
            $expectedPackage = @($Definition.packages | Where-Object { [string]$_.name -ceq $name })
            if ($expectedPackage.Count -ne 1) {
                $problems.Add('A resolved LocalTarball package is not named by the console overlay definition.')
            }
            else {
                $expectedPath = ("$OverlayStateRelative/$OverlayPackageFolderName/$([string]$expectedPackage[0].file)").Replace('\', '/')
                if ($path -cne $expectedPath) {
                    $problems.Add("A resolved LocalTarball package does not match the overlay archive path: $($expectedPackage[0].file).")
                }
            }
        }
    }

    if (-not $playFabSdkFound) {
        $problems.Add('The resolved package list has no microsoft.playfab.sdk package.')
    }
    if ($sdkPinnedSchema) {
        $accepted = Get-PlayFabSdkAtCommit $RepoRoot ([string]$Record.commit)
        if ($accepted.Problems.Count -gt 0) {
            $problems.Add("The build commit has no PlayFab SDK that the checks accept: $($accepted.Problems -join ' ')")
        }
        elseif (-not (Test-PlayFabSdkRecord $Record.playFabSdk $accepted)) {
            $problems.Add('The build used a PlayFab SDK other than the one that its commit accepts.')
        }
    }
    foreach ($overlayPackage in @($Definition.packages)) {
        if (-not $packageNames.Contains([string]$overlayPackage.name)) {
            $problems.Add('The resolved package list has no package named by the console overlay definition.')
        }
    }
    return [string[]]$problems.ToArray()
}

function Test-RepositoryPackagePath([string]$Path) {
    return $Path.Length -gt 0 -and $Path -cmatch '^(?!/)(?!(?:.*/)?\.\.(?:/|$))[A-Za-z0-9._ -]+(?:/[A-Za-z0-9._ -]+)*$' -and $Path -notmatch '\\|:'
}

function Test-RepositoryPathTrackedAtCommit([string]$RepoRoot, [string]$Commit, [string]$Path) {
    if ($Commit -cnotmatch '^(?:[0-9a-f]{40}|[0-9a-f]{64})$') { return $false }
    $output = Invoke-OverlayGit $RepoRoot @('ls-tree', '-r', '--full-tree', '--name-only', $Commit, '--', ":(literal)$Path")
    return $null -ne $output -and $output.Length -gt 0
}

# The PlayFab SDK that the files of the commit accept, by the rule of tools/shared/SdkPin.ps1.
function Get-PlayFabSdkAtCommit([string]$RepoRoot, [string]$Commit) {
    if ($Commit -cnotmatch '^(?:[0-9a-f]{40}|[0-9a-f]{64})$') { return Get-SdkSource '' '' '' $false }
    $manifestText = Invoke-OverlayGit $RepoRoot @('show', "${Commit}:Packages/manifest.json")
    $recordText = Invoke-OverlayGit $RepoRoot @('show', "${Commit}:$SdkRecordPath")
    $tree = Invoke-OverlayGit $RepoRoot @(Get-SdkCopyTreeArguments $Commit)
    return Get-SdkSource $manifestText $recordText (ConvertFrom-SdkCopyTreeLine $tree) $false
}

function Test-PlayFabSdkRecord($Sdk, $Accepted) {
    $source = (Get-ConsoleTraceabilityRecordField $Sdk 'source').value
    return $source -ceq 'Embedded' -and (Get-ConsoleTraceabilityRecordField $Sdk 'hash').value -ceq $Accepted.Hash
}

# Runs git in the repository without the user's Git configuration. Returns its output, or $null when git fails.
function Invoke-OverlayGit([string]$RepoRoot, [string[]]$Arguments) {
    $start = New-Object System.Diagnostics.ProcessStartInfo
    $start.FileName = 'git'
    $start.WorkingDirectory = $RepoRoot
    $start.Arguments = (@($Arguments | ForEach-Object { ConvertTo-WindowsProcessArgument ([string]$_) }) -join ' ')
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.CreateNoWindow = $true
    foreach ($name in @($start.EnvironmentVariables.Keys | Where-Object { ([string]$_).StartsWith('GIT_', [StringComparison]::OrdinalIgnoreCase) })) {
        $start.EnvironmentVariables.Remove([string]$name)
    }
    $start.EnvironmentVariables['GIT_CONFIG_NOSYSTEM'] = '1'
    $start.EnvironmentVariables['GIT_CONFIG_GLOBAL'] = 'NUL'
    try {
        $process = [System.Diagnostics.Process]::Start($start)
        if ($null -eq $process) { return $null }
        $output = $process.StandardOutput.ReadToEnd()
        $null = $process.StandardError.ReadToEnd()
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) { return $null }
        return $output
    }
    catch {
        return $null
    }
}

function ConvertTo-WindowsProcessArgument([string]$Value) {
    if ($Value.Length -gt 0 -and $Value -notmatch '[\s"]') { return $Value }
    $builder = New-Object System.Text.StringBuilder
    [void]$builder.Append('"')
    $slashes = 0
    foreach ($character in $Value.ToCharArray()) {
        if ($character -eq '\') { $slashes++; continue }
        if ($character -eq '"') {
            [void]$builder.Append('\' * (2 * $slashes + 1))
            [void]$builder.Append('"')
        }
        else {
            [void]$builder.Append('\' * $slashes)
            [void]$builder.Append($character)
        }
        $slashes = 0
    }
    [void]$builder.Append('\' * (2 * $slashes))
    [void]$builder.Append('"')
    return $builder.ToString()
}

function Read-TextWithoutCr([string]$Path) {
    return [System.IO.File]::ReadAllText($Path).Replace("`r`n", "`n")
}

function Write-TextLf([string]$Path, [string]$Text) {
    $utf8 = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($Path, $Text.Replace("`r`n", "`n"), $utf8)
}
