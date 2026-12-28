Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$journal = [IO.File]::ReadAllText((Join-Path $root 'src/PublisherStudio.Web/Services/OrganicPlugins/OrganicWireTrafficJournal.cs'))
$options = [IO.File]::ReadAllText((Join-Path $root 'src/PublisherStudio.Web/BusinessObjects/OrganicWireTrafficOptions.cs'))
foreach ($pattern in @('WriteFile\(entry, traffic\)', 'JsonSerializer\.Serialize\(entry\)', 'File\.AppendAllText', 'File\.Move\(path, path \+ "\.previous", overwrite: true\)', 'fileSync')) {
    if ($journal -notmatch $pattern) { throw "PublisherStudio 1-Wire disk file contract missing: $pattern" }
}
foreach ($pattern in @('FileLoggingEnabled', 'FilePath', 'MaximumFileBytes')) {
    if ($options -notmatch $pattern) { throw "PublisherStudio traffic option missing: $pattern" }
}
$config = Get-Content -LiteralPath (Join-Path $root 'src/PublisherStudio.Web/appsettings.json') -Raw | ConvertFrom-Json
if ($config.OrganicPlugins.Traffic.FileLoggingEnabled -ne $true -or [long]$config.OrganicPlugins.Traffic.MaximumFileBytes -lt 1048576) {
    throw 'PublisherStudio 1-Wire disk journal is not enabled with a bounded rotation policy.'
}
function Get-PublisherProjectVersion([xml]$Project, [string]$Path) {
    $nodes = @($Project.SelectNodes('/Project/PropertyGroup/Version'))
    if ($nodes.Count -ne 1) {
        throw "${Path}: expected one project Version, found $($nodes.Count). Declare the product version once."
    }
    $version = $null
    if (-not [version]::TryParse($nodes[0].InnerText.Trim(), [ref]$version)) {
        throw "${Path}: set Version to the numeric PublisherStudio version."
    }
    return $version
}
$webPath = 'src/PublisherStudio.Web/PublisherStudio.Web.csproj'
$installerPath = 'src/PublisherStudio.InstallerConsole/PublisherStudio.InstallerConsole.csproj'
$webVersion = Get-PublisherProjectVersion ([xml](Get-Content -LiteralPath (Join-Path $root $webPath) -Raw)) $webPath
$installerVersion = Get-PublisherProjectVersion ([xml](Get-Content -LiteralPath (Join-Path $root $installerPath) -Raw)) $installerPath
if ($webVersion -lt [version]'4.7.6' -or $webVersion -ne $installerVersion) {
    throw "$webPath ($webVersion) and $installerPath ($installerVersion) must share a version of 4.7.6 or later."
}
Write-Host 'PublisherStudio dedicated 1-Wire traffic file source contracts passed.' -ForegroundColor Green
