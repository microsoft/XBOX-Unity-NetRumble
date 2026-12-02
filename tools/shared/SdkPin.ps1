$SdkPinPackage = 'microsoft.playfab.sdk'
$SdkCopyPath = "Packages/$SdkPinPackage"
$SdkRecordPath = 'tools/release-dependencies.json'
$SdkObjectIdPattern = '\A(?:[0-9a-f]{40}|[0-9a-f]{64})\z'
$SdkRepositoryPattern = '\Ahttps://github\.com/[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+\z'

function Get-SdkCopyTreeArguments([string]$Revision) {
    return @('ls-tree', '--full-tree', $Revision, '--', $SdkCopyPath)
}

function Get-SdkCopyStatusArguments {
    return @('status', '--porcelain', '--ignored', '--untracked-files=all', '--', $SdkCopyPath)
}

function ConvertFrom-SdkCopyTreeLine([string]$Text) {
    if ($Text -cmatch '\A040000 tree (?<id>[0-9a-f]{40}(?:[0-9a-f]{24})?)\t') {
        return $Matches.id
    }
    return ''
}

function Get-SdkRecord([string]$RecordText) {
    $record = Get-SdkPinField (ConvertFrom-SdkPinJson $RecordText) 'playFabSdk'
    $hash = Get-SdkPinField $record 'hash'
    $repository = Get-SdkPinField $record 'sourceRepository'
    $commit = Get-SdkPinField $record 'sourceCommit'
    if ($hash -isnot [string] -or $hash -cnotmatch $SdkObjectIdPattern -or
        $repository -isnot [string] -or $repository -cnotmatch $SdkRepositoryPattern -or
        $commit -isnot [string] -or $commit -cnotmatch $SdkObjectIdPattern) {
        return $null
    }
    return [pscustomobject]@{ Hash = $hash; SourceRepository = $repository; SourceCommit = $commit }
}

function Get-SdkSource {
    param(
        [string]$ManifestText,
        [string]$RecordText,
        [string]$CopyHash,
        [bool]$CopyChanged
    )
    $problems = New-Object System.Collections.Generic.List[string]
    $dependencies = Get-SdkPinField (ConvertFrom-SdkPinJson $ManifestText) 'dependencies'
    if ($dependencies -isnot [System.Management.Automation.PSCustomObject]) {
        $problems.Add('Packages/manifest.json has no dependencies object.')
    }
    else {
        $entry = Get-SdkPinField $dependencies $SdkPinPackage
        if ($null -ne $entry) {
            $problems.Add("Packages/manifest.json names $SdkPinPackage as '$entry'. " +
                "The SDK comes only from the copy in $SdkCopyPath, so remove the entry.")
        }
    }

    if ($CopyChanged) {
        $problems.Add("$SdkCopyPath has a change that no commit has. Commit the change, or remove it.")
    }
    $record = Get-SdkRecord $RecordText
    if ($null -eq $record) {
        $problems.Add("$SdkRecordPath has no playFabSdk object with a hash, a sourceRepository and a sourceCommit.")
    }
    if ($CopyHash.Length -eq 0) {
        $problems.Add("$SdkCopyPath is not in the commit. The PlayFab SDK must come from that copy.")
    }
    elseif ($null -ne $record -and $CopyHash -cne $record.Hash) {
        $problems.Add("$SdkCopyPath has the Git tree ID $CopyHash, and $SdkRecordPath records $($record.Hash).")
    }

    $accepted = $problems.Count -eq 0
    return [pscustomobject]@{
        Source   = $(if ($accepted) { 'Embedded' } else { '' })
        Hash     = $(if ($accepted) { $CopyHash } else { '' })
        Problems = [string[]]$problems.ToArray()
    }
}

function ConvertFrom-SdkPinJson([string]$JsonText) {
    if ([string]::IsNullOrEmpty($JsonText)) {
        return $null
    }
    try {
        return ConvertFrom-Json -InputObject $JsonText
    }
    catch {
        return $null
    }
}

function Get-SdkPinField($Object, [string]$Name) {
    if ($Object -isnot [System.Management.Automation.PSCustomObject]) {
        return $null
    }
    $property = $Object.PSObject.Properties[$Name]
    if ($null -eq $property) {
        return $null
    }
    return $property.Value
}
