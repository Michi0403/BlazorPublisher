[CmdletBinding()]
param(
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+$')][string]$Version = '2.1.1',
    [string]$PackageDirectory = '',
    [string]$PackageUrl = '',
    [string]$LocalGptRepository = '',
    [switch]$ForceDownload,
    [string]$PackagePathOverride = '',
    [string]$ExpectedSha256 = '',
    [switch]$Release,
    [switch]$Bundled
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'WireProtocolPackage.Common.ps1')
$repositoryRoot = Split-Path -Parent $PSScriptRoot
if (!$PackageDirectory) { $PackageDirectory = Join-Path $repositoryRoot 'packages' }
$PackageDirectory = [IO.Path]::GetFullPath($PackageDirectory.Trim().Trim('"'))
$packageName = "LocalGPT.WireProtocolVersion.$Version.nupkg"
$packagePath = Join-Path $PackageDirectory $packageName
if ($ExpectedSha256 -and $ExpectedSha256 -notmatch '^[0-9a-f]{64}$') { throw 'Expected a 64-digit 1-Wire SHA-256.' }
if (($PackagePathOverride -and $PackageUrl) -or ($Bundled -and ($PackagePathOverride -or $PackageUrl -or $ForceDownload))) {
    throw 'Select only one 1-Wire package file, download or bundled package.'
}
if ($Bundled -and $Release -and !$ExpectedSha256) {
    throw 'For an offline PublisherStudio release pass -WireProtocolPackageSha256 from the LocalGPT release manifest.'
}

function Find-LocalGptWirePackage {
    $repository = if ($LocalGptRepository) { $LocalGptRepository } else { [string]$env:LOCALGPT_REPOSITORY }
    $explicit = ![string]::IsNullOrWhiteSpace($repository)
    if (!$explicit) { $repository = Join-Path (Split-Path -Parent $repositoryRoot) 'LocalGPT' }
    # The last successful handoff survives Debug packs and custom -ReleaseOutputRoot paths.
    $locations = @('packages/release')
    # A development pack can replace packages/<id> without changing its version.
    if (!$Release -or $ExpectedSha256) { $locations += 'packages' }
    $locations += @('artifacts/release/protocol','artifacts/release')
    foreach ($relative in $locations) {
        $path = Join-Path (Join-Path $repository $relative) $packageName
        if (Test-Path -LiteralPath $path -PathType Leaf) { return $path }
    }
    if ($explicit) { throw "No $packageName in $repository. Build LocalGPT first or pass -WireProtocolPackagePath." }
}

function Get-LockName {
    param([Parameter(Mandatory)][string]$Value)
    $bytes = [Text.Encoding]::UTF8.GetBytes($Value.ToLowerInvariant())
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = $sha.ComputeHash($bytes) } finally { $sha.Dispose() }
    return 'PublisherStudio.WireProtocol.' + ([BitConverter]::ToString($hash, 0, 12).Replace('-', ''))
}

New-Item -ItemType Directory -Path $PackageDirectory -Force | Out-Null
$mutex = New-Object System.Threading.Mutex($false, (Get-LockName -Value $packagePath))
$hasLock = $false
$download = $null
try {
    try { $hasLock = $mutex.WaitOne([TimeSpan]::FromMinutes(3)) }
    catch [System.Threading.AbandonedMutexException] { $hasLock = $true }
    if (!$hasLock) { throw "Timed out waiting for another restore to prepare $packageName." }

    $source = $PackagePathOverride
    if ($Bundled) { $source = $packagePath }
    if (!$source -and !$PackageUrl) { $source = Find-LocalGptWirePackage }
    if (!$source -and !$PackageUrl -and !$ForceDownload) {
        # Only a pinned cache may stand in for LocalGPT during a release.
        if ($ExpectedSha256 -or !$Release) {
            if (Test-Path -LiteralPath $packagePath -PathType Leaf) {
                try { $null = Get-WirePackageIdentity $packagePath $Version $ExpectedSha256; $source = $packagePath }
                catch { Write-Host 'The local 1-Wire cache needs a verified replacement.' }
            }
        }
        if (!$source -and !$Release) {
            $localData = [Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
            if ($localData) {
                $cached = Join-Path $localData "LocalGPT/NuGet/$packageName"
                if (Test-Path -LiteralPath $cached -PathType Leaf) { $source = $cached }
            }
        }
    }
    if (!$source) {
        if (!$PackageUrl) { $PackageUrl = "https://github.com/Michi0403/LocalGPT/releases/latest/download/$packageName" }
        $download = "$packagePath.$([guid]::NewGuid().ToString('N')).download"
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
        try { Invoke-WebRequest -Uri $PackageUrl -OutFile $download -UseBasicParsing }
        catch { throw "Cannot download $packageName. Supply the verified LocalGPT package file or repository." }
        $source = $download
    }
    $identity = Get-WirePackageIdentity $source $Version $ExpectedSha256
    Copy-WirePackage $identity $packagePath
    Write-Host "Selected LocalGPT 1-Wire $Version SHA-256 $($identity.Sha256)."
    return $packagePath
} finally {
    if ($download -and (Test-Path -LiteralPath $download)) { Remove-Item -LiteralPath $download -Force }
    if ($hasLock) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
}
