param([string]$MSBuildPath)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).ProviderPath
$projectSource = Join-Path $repositoryRoot 'src/PublisherStudio.Web/PublisherStudio.Web.csproj'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$fixture = [IO.Path]::GetFullPath((Join-Path $tempRoot ('PublisherStudio-StaticAssets-' + [Guid]::NewGuid().ToString('N'))))
if ([IO.Path]::GetDirectoryName($fixture) -ne $tempRoot.TrimEnd([IO.Path]::DirectorySeparatorChar)) {
    throw "Static asset fixture must be directly inside the temporary directory: $fixture"
}

$assetDirectory = Join-Path $fixture 'wwwroot/vendor/devextreme-dist/js/vectormap-utils'
$staleDirectory = Join-Path $fixture 'wwwroot/vendor/devextreme-dist.stale-fixture'
$project = Join-Path $fixture 'PublisherStudio.Web.csproj'
$prepareScript = Join-Path $fixture 'Prepare-FixtureAssets.ps1'
[void][IO.Directory]::CreateDirectory($assetDirectory)
try {
    [void][IO.Directory]::CreateDirectory($staleDirectory)
    Copy-Item -LiteralPath $projectSource -Destination $project
    Set-Content -LiteralPath (Join-Path $assetDirectory 'dx.vectormaputils.node.js') -Value '// Previous package layout'
    Set-Content -LiteralPath (Join-Path $staleDirectory 'backup.js') -Value '// Failed cleanup after package replacement'
    Set-Content -LiteralPath (Join-Path $fixture 'wwwroot/vendor/maintained.txt') -Value 'Maintained asset'
    Set-Content -LiteralPath $prepareScript -Value @'
param([switch]$EnsureCurrent, [string]$ExpectedVersion)
$ErrorActionPreference = 'Stop'
$vendorRoot = Join-Path $PSScriptRoot 'wwwroot/vendor'
$oldAsset = Join-Path $vendorRoot 'devextreme-dist/js/vectormap-utils/dx.vectormaputils.node.js'
Remove-Item -LiteralPath $oldAsset
Set-Content -LiteralPath (Join-Path $vendorRoot 'devextreme-dist/js/replacement.js') -Value '// Current package'
Set-Content -LiteralPath (Join-Path $vendorRoot 'devextreme-license.js') -Value '// Fixture license'
Set-Content -LiteralPath (Join-Path $vendorRoot 'devextreme-license.version') -Value $ExpectedVersion
'@
    Set-Content -LiteralPath (Join-Path $fixture 'Directory.Build.targets') -Value @'
<Project>
  <Target Name="AssertPreparedAssets" DependsOnTargets="ResolveProjectStaticWebAssets">
    <ItemGroup>
      <Replacement Include="@(StaticWebAsset)" Condition="'%(StaticWebAsset.Filename)' == 'replacement'" />
      <License Include="@(StaticWebAsset)" Condition="'%(StaticWebAsset.Filename)' == 'devextreme-license'" />
      <Maintained Include="@(StaticWebAsset)" Condition="'%(StaticWebAsset.Filename)' == 'maintained'" />
      <Stale Include="@(StaticWebAsset)" Condition="'%(StaticWebAsset.Filename)' == 'backup' or '%(StaticWebAsset.Filename)' == 'dx.vectormaputils.node'" />
    </ItemGroup>
    <Error Condition="'@(Replacement->Count())' != '1' or '@(License->Count())' != '2' or '@(Maintained->Count())' != '1'" Text="Current generated and maintained static assets must each be discovered once." />
    <Error Condition="'@(Stale)' != ''" Text="Stale files must stay out of the static web assets: @(Stale)" />
  </Target>
</Project>
'@
    $powerShell = (Get-Process -Id $PID).Path
    $arguments = @($project, '-nologo', '-v:minimal', '-t:AssertPreparedAssets',
        "-p:PublisherStudioPrepareDevExpressAssetsScript=$prepareScript",
        "-p:RepositoryPowerShell=$powerShell", '-p:RepositoryPowerShellArguments=-NoProfile -NonInteractive')
    foreach ($prepare in @('true', 'false')) {
        $buildArguments = $arguments + "-p:PrepareSpreadsheetAssetsOnBuild=$prepare"
        if ($MSBuildPath) { & $MSBuildPath @buildArguments }
        else { & dotnet msbuild @buildArguments }
        if ($LASTEXITCODE -ne 0) { throw "Static asset build failed with PrepareSpreadsheetAssetsOnBuild=$prepare." }
    }
    Write-Host 'Static web assets passed for replacement during build and reuse of already prepared files.'
}
finally {
    Remove-Item -LiteralPath $fixture -Recurse -Force
}
