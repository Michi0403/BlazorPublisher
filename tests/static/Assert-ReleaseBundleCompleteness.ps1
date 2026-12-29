[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$releasePath = Join-Path $root 'Build-Release.ps1'
$tokens = $null
$errors = $null
$scriptAst = [System.Management.Automation.Language.Parser]::ParseFile($releasePath, [ref]$tokens, [ref]$errors)
if ($errors.Count -ne 0) { throw "Could not parse $releasePath." }
$names = @('Resolve-ReleaseProfile', 'Get-RequiredRuntimeArtifactNames', 'Test-ExistingReleaseBundleComplete')
foreach ($name in $names) {
    $definition = $scriptAst.Find({
        param($node)
        $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $name
    }, $false)
    if ($null -eq $definition) { throw "Missing release function $name." }
    . ([scriptblock]::Create($definition.Extent.Text))
}

$artifacts = Join-Path ([IO.Path]::GetTempPath()) ('PublisherStudioBundle-' + [guid]::NewGuid().ToString('N'))
$version = '5.0.4'
$directory = Join-Path $artifacts $version
$wireProtocolPackageName = 'LocalGPT.WireProtocolVersion.2.1.1.nupkg'
$releasePackagingPackageName = 'LocalGPT.ReleasePackaging.1.1.3.nupkg'
$script:releaseSourceFingerprint = '1' * 64
$IncludeArchPackage = $IncludeFlatpak = $false
$RequireOptionalNativePackages = $false
$mac = @(Get-RequiredRuntimeArtifactNames 'osx-arm64' $version)
$full = $mac + @(Get-RequiredRuntimeArtifactNames 'linux-x64' $version) + @(Get-RequiredRuntimeArtifactNames 'win-x64' $version)

try {
    $null = New-Item -ItemType Directory -Path $directory
    $partial = @($wireProtocolPackageName, "PublisherStudio-$version.pdf", 'THIRD-PARTY-NOTICES.md') + $mac
    foreach ($file in $partial) {
        [IO.File]::WriteAllText((Join-Path $directory $file), $file)
    }
    [IO.File]::WriteAllText((Join-Path $directory 'SOURCE-SHA256.txt'), $script:releaseSourceFingerprint)

    function Write-Checksums {
        $lines = @(foreach ($file in Get-ChildItem -LiteralPath $directory -File) {
            if ($file.Name -ne 'SHA256SUMS.txt') {
                "$((Get-FileHash -LiteralPath $file.FullName).Hash)  $($file.Name)"
            }
        })
        [IO.File]::WriteAllLines((Join-Path $directory 'SHA256SUMS.txt'), [string[]]$lines)
    }

    Write-Checksums
    if (Test-ExistingReleaseBundleComplete -Version $version -RequiredArtifacts $mac) {
        throw 'A release bundle without the packaging-helper NuGet was accepted.'
    }
    [IO.File]::WriteAllText((Join-Path $directory $releasePackagingPackageName), $releasePackagingPackageName)
    Write-Checksums
    if (-not (Test-ExistingReleaseBundleComplete -Version $version -RequiredArtifacts $mac)) {
        throw 'A complete macOS runtime bundle was rejected.'
    }
    if (Test-ExistingReleaseBundleComplete -Version $version -RequiredArtifacts $full) {
        throw 'A macOS-only bundle was accepted for a multi-runtime release.'
    }
    foreach ($file in $full | Where-Object { $_ -notin $mac }) {
        [IO.File]::WriteAllText((Join-Path $directory $file), $file)
    }
    Write-Checksums
    if (-not (Test-ExistingReleaseBundleComplete -Version $version -RequiredArtifacts $full)) {
        throw 'The complete multi-runtime bundle was rejected.'
    }
    foreach ($asset in 'linx64.zip','setuplinx64.zip') {
        $path = Join-Path $directory $asset
        if ($asset -cnotin $full) { throw "$asset was missing from the required release files." }
        [IO.File]::Delete($path)
        Write-Checksums
        if (Test-ExistingReleaseBundleComplete -Version $version -RequiredArtifacts $full) {
            throw "A complete checksum list without $asset was accepted."
        }
        [IO.File]::WriteAllText($path, $asset)
        Write-Checksums
    }
    $IncludeFlatpak = $true
    $linux = @(Get-RequiredRuntimeArtifactNames 'linux-x64' $version)
    if ("PublisherStudio-$version-linux-x64-full.flatpak" -cnotin $linux -or
        (Test-ExistingReleaseBundleComplete -Version $version -RequiredArtifacts $linux)) {
        throw 'A Linux bundle without its requested Flatpak was accepted.'
    }
    $IncludeFlatpak = $false
    $script:releaseSourceFingerprint = '2' * 64
    if (Test-ExistingReleaseBundleComplete -Version $version -RequiredArtifacts $full) {
        throw 'A bundle from a different source fingerprint was accepted.'
    }
}
finally {
    Remove-Item -LiteralPath $artifacts -Recurse -Force -ErrorAction SilentlyContinue
}
Write-Host 'PublisherStudio bundle validation passed for complete, partial and stale-source fixtures.' -ForegroundColor Green
