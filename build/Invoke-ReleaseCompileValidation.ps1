param(
    [Parameter(Mandatory)][string]$Solution,
    [ValidateSet('Release', 'Debug')][string]$Configuration = 'Release',
    [ValidateSet('None', 'Update', 'UpdateWithSudo')][string]$DotNetWorkloads = 'None'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$solutionPath = [IO.Path]::GetFullPath((Join-Path $repositoryRoot $Solution))
if (-not $solutionPath.StartsWith($repositoryRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'The validation solution must be inside this repository.'
}
if (-not (Test-Path -LiteralPath $solutionPath -PathType Leaf)) { throw "Solution not found: $Solution" }
$logRoot = Join-Path $repositoryRoot 'artifacts/validation'
New-Item -ItemType Directory -Path $logRoot -Force | Out-Null
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
& (Join-Path $PSScriptRoot 'Assert-PowerShellCompatibility.ps1')
& (Join-Path $PSScriptRoot 'Assert-OneWireTrafficFile.ps1')
& (Join-Path $PSScriptRoot 'Update-JavaScriptDiagnosticsManifest.ps1')
& (Join-Path $PSScriptRoot 'Assert-JavaScriptDiagnostics.ps1')
& (Join-Path $repositoryRoot 'build/Initialize-DotNetBuildTools.ps1') -ToolManifest '.config/dotnet-tools.json' -DotNetWorkloads $DotNetWorkloads

# Build targets retain every normal maintenance guard. This path deliberately stops
# before documentation generation, native packaging, setup or application launch.
$runtimeProperties = @(if (-not [Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Windows)) {
    '-p:RuntimeIdentifier=', '-p:RuntimeIdentifiers='
})
Push-Location -LiteralPath $repositoryRoot
try {
    & dotnet build $solutionPath --configuration $Configuration --verbosity minimal '-p:BuildPublisherStudioDocumentation=false' "-p:RestoreConfigFile=$(Join-Path $repositoryRoot 'NuGet.Config')" @runtimeProperties 2>&1 |
        Tee-Object -FilePath (Join-Path $logRoot 'release-compile.log')
    if ($LASTEXITCODE -ne 0) { throw "Release compilation failed with exit code $LASTEXITCODE. See artifacts/validation/release-compile.log." }
}
finally {
    Pop-Location
}
Write-Host 'Release compilation and build-time maintenance checks passed. No build output was executed.'
