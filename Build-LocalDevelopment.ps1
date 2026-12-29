param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug",
    [string]$WireProtocolVersion = "2.1.1",
    [string]$WireProtocolPackageUrl = "",
    [string]$LocalGptRepository = "",
    [switch]$RefreshWireProtocolPackage,
    [switch]$UseWireProtocolPackage,
    [switch]$Clean,
    [ValidateSet('None', 'Update', 'UpdateWithSudo')][string]$DotNetWorkloads = 'None',
    [string]$WireProtocolPackagePath = "",
    [string]$WireProtocolPackageSha256 = ""
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

function Initialize-BuildConsoleEncoding {
    if ([Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Windows)) {
        $utf8 = New-Object Text.UTF8Encoding($false)
        [Console]::InputEncoding = $utf8
        [Console]::OutputEncoding = $utf8
        $global:OutputEncoding = $utf8
    }
}
Initialize-BuildConsoleEncoding
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
. (Join-Path $root 'build/RepositoryBuildLock.Common.ps1')
$repositoryBuildLock = Enter-PublisherStudioRepositoryBuildLock -RepositoryRoot $root -Operation 'the development build'
try {
. (Join-Path $root 'build/WireProtocolPackage.Common.ps1')
. (Join-Path $root 'build/RepositoryBuildStorage.Common.ps1')
$buildStorage = Initialize-Future2RepositoryBuildStorage -RepositoryRoot $root
# Use the same parser and repository-cache contract as Build-Release.ps1 before restore.
& (Join-Path $root 'build/Assert-PowerShellCompatibility.ps1')
& (Join-Path $root ([IO.Path]::Combine('build', 'Assert-SourcePackagePrerequisites.ps1'))) -RepositoryRoot $root
& (Join-Path $root ([IO.Path]::Combine('build', 'Assert-CrossPlatformBoundaries.ps1'))) -RepositoryRoot $root
& (Join-Path $root 'build/Initialize-DotNetBuildTools.ps1') -ToolManifest '.config/dotnet-tools.json' -DotNetWorkloads $DotNetWorkloads
Write-Host "Refreshing reviewed PublisherStudio frontend SHA-256 inventory before the ordered CLI build..." -ForegroundColor DarkCyan
& (Join-Path $root 'build/Update-JavaScriptDiagnosticsManifest.ps1')
& (Join-Path $root 'build/Assert-JavaScriptDiagnostics.ps1')
& (Join-Path $root 'build/Assert-InteractiveServerRenderModes.ps1')
& (Join-Path $root 'build/Assert-PanelStudioAuthoringGeometry.ps1')
& (Join-Path $root 'build/Assert-PanelStudioInteractionLifecycle.ps1')
& (Join-Path $root 'build/Assert-PanelStudioPersistence.ps1')
& (Join-Path $root 'build/Assert-XmlDocumentationCoverage.ps1')
$webProject = Join-Path $root "src/PublisherStudio.Web/PublisherStudio.Web.csproj"
$setupProject = Join-Path $root "src/PublisherStudio.InstallerConsole/PublisherStudio.InstallerConsole.csproj"
$packageDirectory = Join-Path $root "packages"

# Report narrow protocol/wiring findings without blocking local development.
& (Join-Path $root "build/Assert-OneWireArchitecture.ps1")
& (Join-Path $root "build/Assert-OneWireTrafficFile.ps1")
& (Join-Path $root "build/Assert-InstallerWorkflow.ps1")

function Invoke-DotNet {
    param([Parameter(Mandatory)][string[]]$Arguments, [Parameter(Mandatory)][string]$FailureMessage)
    Push-Location -LiteralPath $root
    try {
        & dotnet @Arguments
        if ($LASTEXITCODE -ne 0) { throw $FailureMessage }
    }
    finally {
        Pop-Location
    }
}

if ($UseWireProtocolPackage) {
    Write-Host "PublisherStudio is package-only now; -UseWireProtocolPackage is retained as a harmless compatibility switch." -ForegroundColor DarkYellow
}

$ensureArguments = @{
    Version = $WireProtocolVersion
    PackageDirectory = $packageDirectory
    PackageUrl = $WireProtocolPackageUrl
    LocalGptRepository = $LocalGptRepository
    PackagePathOverride = $WireProtocolPackagePath
    ExpectedSha256 = $WireProtocolPackageSha256
}
if ($RefreshWireProtocolPackage) { $ensureArguments.ForceDownload = $true }
$wirePath = & (Join-Path $root "build/Ensure-WireProtocolPackage.ps1") @ensureArguments
$wireIdentity = Get-WirePackageIdentity $wirePath $WireProtocolVersion $WireProtocolPackageSha256
Sync-WireRestoreCache $wireIdentity $buildStorage.NuGetPackages

$wireProperties = @(
    "-p:LocalGptWireProtocolVersion=$WireProtocolVersion",
    "-p:LocalGptWireProtocolPackageDirectory=$packageDirectory",
    "-p:RestoreAdditionalProjectSources=$packageDirectory",
    "-p:SkipWireProtocolBootstrap=true",
    "-p:BuildPublisherStudioDocumentation=true",
    "-p:SeedPublisherStudioGitHubPagesSnapshotOnBuild=true"
)

if ($Clean) {
    Write-Host "Cleaning PublisherStudio web and installer build outputs ($Configuration)..." -ForegroundColor Cyan
    Invoke-DotNet -Arguments (@("clean", $webProject, "-c", $Configuration, "-m:1") + $wireProperties) -FailureMessage "PublisherStudio.Web clean failed."
    Invoke-DotNet -Arguments @("clean", $setupProject, "-c", $Configuration, "-m:1") -FailureMessage "PublisherStudio installer clean failed."
}

$restoreOptions = @("--disable-parallel","--force-evaluate")
Write-Host "Restoring PublisherStudio.Web after the protocol package is available..." -ForegroundColor Cyan
Invoke-DotNet -Arguments (@("restore", $webProject) + $restoreOptions + $wireProperties) -FailureMessage "PublisherStudio.Web restore failed."
Write-Host "Restoring PublisherStudio installer..." -ForegroundColor Cyan
Invoke-DotNet -Arguments (@("restore", $setupProject) + $restoreOptions) -FailureMessage "PublisherStudio installer restore failed."

Write-Host "Building PublisherStudio.Web as a single ordered project..." -ForegroundColor Cyan
Invoke-DotNet -Arguments (@("build", $webProject, "-c", $Configuration, "--no-restore", "-maxcpucount:1") + $wireProperties) -FailureMessage "PublisherStudio.Web build failed."
Assert-WirePayload $wireIdentity (Join-Path (Split-Path -Parent $webProject) "bin/$Configuration/net10.0")
Write-Host "Building PublisherStudio installer after the web project..." -ForegroundColor Cyan
Invoke-DotNet -Arguments @("build", $setupProject, "-c", $Configuration, "--no-restore", "-maxcpucount:1") -FailureMessage "PublisherStudio installer build failed."

Write-Host "PublisherStudio development build succeeded in authoritative NuGet package mode." -ForegroundColor Green
}
finally {
    $repositoryBuildLock.Dispose()
}
