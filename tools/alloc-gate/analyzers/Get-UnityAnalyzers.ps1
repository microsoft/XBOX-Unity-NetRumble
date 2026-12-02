<#
.SYNOPSIS
    Gets the pinned Microsoft.Unity.Analyzers package and prints the full path of its analyzer DLL.

.DESCRIPTION
    1. Finds the package download address in the service index of each NuGet feed, in order. When -FeedIndex is
       given, the feeds are the feeds of -FeedIndex. When it is not given, the feeds are nuget.org, and then each feed
       of the environment variable NETRUMBLE_NUGET_FEEDS: a list of service index addresses with a semicolon between
       two of them. On a network that blocks nuget.org, set NETRUMBLE_NUGET_FEEDS to a NuGet feed that the network
       allows. A feed that does not answer in 30 seconds, or that does not give the package, fails, and the script
       tries the next feed.
    2. Downloads the pinned version to out\analyzers, unless that folder already has it.
    3. Checks the package's SHA-256 against the pinned value, and stops when they differ.
    4. Extracts Microsoft.Unity.Analyzers.dll and prints its full path.

    The Editorless build passes the printed path to the compiler with -a: (README.md, "Unity analyzers").
    Exit codes: 0 = the DLL is ready; 1 = any failure. Works in Windows PowerShell 5.1 and PowerShell 7.
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [string[]]$FeedIndex = @('https://api.nuget.org/v3/index.json')
)

Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$ExitSuccess = 0
$ExitFailure = 1
$FeedIndexGiven = $PSBoundParameters.ContainsKey('FeedIndex')
$ExtraFeedsVariable = 'NETRUMBLE_NUGET_FEEDS'
$PackageId = 'microsoft.unity.analyzers'
$PackageVersion = '1.28.0'
$PackageSha256 = '8B5FCFC94090A5D925A84C78B0091962A8ACCD682EF978C4753CFFBC01CEFB21'
$AnalyzerEntry = 'analyzers/dotnet/cs/Microsoft.Unity.Analyzers.dll'
$PackageBaseAddressType = 'PackageBaseAddress/3.0.0'
$FeedTimeoutSeconds = 30

$OutDir = Join-Path (Join-Path (Split-Path -Parent $PSScriptRoot) 'out') 'analyzers'
$Package = Join-Path $OutDir "$PackageId.$PackageVersion.nupkg"
$Analyzer = Join-Path (Join-Path $OutDir $PackageVersion) 'Microsoft.Unity.Analyzers.dll'

function Get-FeedList {
    if ($FeedIndexGiven) { return @($FeedIndex) }
    $extraFeeds = [Environment]::GetEnvironmentVariable($ExtraFeedsVariable)
    if ([string]::IsNullOrWhiteSpace($extraFeeds)) { return @($FeedIndex) }
    return @($FeedIndex) + @($extraFeeds.Split(';') | ForEach-Object { $_.Trim() } | Where-Object { $_ -ne '' })
}

function Get-PackageUrl([string]$Feed) {
    $index = Invoke-RestMethod -Uri $Feed -UseBasicParsing -TimeoutSec $FeedTimeoutSeconds
    $resource = @($index.resources | Where-Object { $_.'@type' -eq $PackageBaseAddressType }) | Select-Object -First 1
    if ($null -eq $resource) { throw "$Feed has no $PackageBaseAddressType resource." }
    $baseAddress = $resource.'@id'.TrimEnd('/')
    return "$baseAddress/$PackageId/$PackageVersion/$PackageId.$PackageVersion.nupkg"
}

function Get-PackageSha256 {
    try {
        return (Get-FileHash -LiteralPath $Package -Algorithm SHA256).Hash.ToUpperInvariant()
    }
    catch [System.Management.Automation.ItemNotFoundException], [System.IO.FileNotFoundException], [System.IO.DirectoryNotFoundException] {
        # No package yet. Windows PowerShell 5.1 reports this as ItemNotFoundException. PowerShell 7 reports FileNotFoundException,
        # or DirectoryNotFoundException when out\analyzers does not exist yet, as on a clean checkout.
        return ''
    }
}

function Save-Package {
    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
    $partial = "$Package.partial"
    $failures = [System.Collections.Generic.List[string]]::new()
    foreach ($feed in @(Get-FeedList)) {
        try {
            Invoke-WebRequest -Uri (Get-PackageUrl $feed) -OutFile $partial -UseBasicParsing -TimeoutSec $FeedTimeoutSeconds
            Move-Item -LiteralPath $partial -Destination $Package -Force
            return
        }
        catch {
            $failures.Add("${feed}: $($_.Exception.Message)")
            Write-Host "Get-UnityAnalyzers.ps1: the feed $feed did not give the package: $($_.Exception.Message)" -ForegroundColor Yellow
            Remove-Item -LiteralPath $partial -Force -ErrorAction SilentlyContinue
        }
    }

    throw "No feed gave the package. The feeds come from -FeedIndex, or from nuget.org and ${ExtraFeedsVariable}. $($failures -join ' ')"
}

function Expand-Analyzer {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Analyzer) | Out-Null
    $zip = [System.IO.Compression.ZipFile]::OpenRead($Package)
    try {
        $entry = $zip.GetEntry($AnalyzerEntry)
        if ($null -eq $entry) { throw "$Package has no $AnalyzerEntry." }
        [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $Analyzer, $true)
    }
    finally {
        $zip.Dispose()
    }
}

try {
    if ((Get-PackageSha256) -ne $PackageSha256) {
        Save-Package
        $actual = Get-PackageSha256
        if ($actual -ne $PackageSha256) {
            throw "SHA-256 mismatch for $Package. Pinned: $PackageSha256. File: $actual."
        }
    }

    Expand-Analyzer
    Write-Output $Analyzer
    $exitCode = $ExitSuccess
}
catch {
    Write-Host "Get-UnityAnalyzers.ps1 FAILED: $($_.Exception.Message)" -ForegroundColor Red
    $exitCode = $ExitFailure
}
exit $exitCode
