param(
    [switch]$SkipPackageRestore,
    [switch]$EnsureCurrent,
    [string]$ExpectedVersion
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$webDirectory = Join-Path $root "src\PublisherStudio.Web"
$prepareModule = Join-Path $webDirectory "tools\prepare-devexpress-assets.mjs"
$packageJsonPath = Join-Path $webDirectory "package.json"
$vendorDirectory = Join-Path $webDirectory "wwwroot\vendor"
$runtimeLicensePath = Join-Path $vendorDirectory "devextreme-license.js"
$runtimeLicenseMetadataPath = Join-Path $vendorDirectory "devextreme-license.meta.json"
$runtimeLicenseVersionPath = Join-Path $vendorDirectory "devextreme-license.version"
$licenseTempDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ("PublisherStudio-DevExtreme-" + $PID + "-" + [Guid]::NewGuid().ToString("N"))
$runtimeLicenseGeneratedPath = Join-Path $licenseTempDirectory "devextreme-license.js"
$previousDevExtremeSourceRoot = $env:PUBLISHERSTUDIO_DEVEXTREME_SOURCE_ROOT


function Get-AssetSha256([string]$Path) {
    $stream = [System.IO.File]::OpenRead($Path)
    try {
        $sha = [System.Security.Cryptography.SHA256]::Create()
        try { return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '').ToLowerInvariant() }
        finally { $sha.Dispose() }
    }
    finally { $stream.Dispose() }
}

function Resolve-ExpectedDevExpressVersion {
    if (-not [string]::IsNullOrWhiteSpace($ExpectedVersion)) {
        return $ExpectedVersion.Trim()
    }

    $projectPath = Join-Path $webDirectory "PublisherStudio.Web.csproj"
    if (-not (Test-Path -LiteralPath $projectPath -PathType Leaf)) {
        throw "PublisherStudio.Web.csproj was not found: $projectPath"
    }

    [xml]$projectXml = Get-Content -LiteralPath $projectPath -Raw
    $versionNodes = @($projectXml.Project.PropertyGroup.DevExpressVersion | Where-Object { -not [string]::IsNullOrWhiteSpace([string]$_) })
    if ($versionNodes.Count -lt 1) {
        throw "PublisherStudio.Web.csproj does not define DevExpressVersion."
    }

    return ([string]$versionNodes[0]).Trim()
}


function Test-PreparedDevExpressAssetsCurrent {
    param(
        [Parameter(Mandatory = $true)][string]$Version
    )

    try {
        $requiredPaths = @(
            (Join-Path $vendorDirectory "devexpress-aspnetcore-spreadsheet\dist\dx-aspnetcore-spreadsheet.js"),
            (Join-Path $vendorDirectory "devexpress-aspnetcore-spreadsheet\dist\dx-aspnetcore-spreadsheet.css"),
            (Join-Path $vendorDirectory "devextreme-dist\js\dx.all.js"),
            (Join-Path $vendorDirectory "devextreme-dist\css\dx.light.css"),
            (Join-Path $vendorDirectory "jquery\jquery.min.js"),
            $runtimeLicensePath,
            $runtimeLicenseMetadataPath,
            $runtimeLicenseVersionPath,
            (Join-Path $vendorDirectory "devextreme-assets.meta.json"),
            (Join-Path $vendorDirectory "devextreme-dist\package.json"),
            (Join-Path $vendorDirectory "devexpress-aspnetcore-spreadsheet\package.json")
        )
        foreach ($requiredPath in $requiredPaths) {
            if (-not (Test-Path -LiteralPath $requiredPath -PathType Leaf)) {
                return $false
            }
        }

        # Replacing a developer key does not change the npm version. Inspect file times
        # only. The DevExpress generator owns all handling of the key itself.
        if ([string]::IsNullOrWhiteSpace($env:DevExpress_License)) {
            $keyName = 'DevExpress_License.txt'
            $keyFiles = if (-not [string]::IsNullOrWhiteSpace($env:DevExpress_LicensePath)) {
                if ([IO.Path]::GetFileName($env:DevExpress_LicensePath) -ceq $keyName) { $env:DevExpress_LicensePath }
                else { Join-Path $env:DevExpress_LicensePath $keyName }
            } else {
                $common = [Environment]::GetFolderPath([Environment+SpecialFolder]::CommonApplicationData)
                if ($common) { Join-Path $common "DevExpress/$keyName" }
                if ($PSVersionTable.PSEdition -eq 'Core' -and $IsLinux) {
                    Join-Path $HOME ".config/DevExpress/$keyName"
                } else {
                    $user = [Environment]::GetFolderPath([Environment+SpecialFolder]::ApplicationData)
                    if ($user) { Join-Path $user "DevExpress/$keyName" }
                }
            }
            foreach ($keyFile in $keyFiles) {
                if (-not (Test-Path -LiteralPath $keyFile -PathType Leaf)) { continue }
                if ([IO.File]::GetLastWriteTimeUtc($keyFile) -gt [IO.File]::GetLastWriteTimeUtc($runtimeLicensePath)) {
                    Write-Host 'The local DevExpress license changed. Refreshing the browser runtime license.'
                    return $false
                }
                break
            }
        }

        $versionMarker = (Get-Content -LiteralPath $runtimeLicenseVersionPath -Raw).Trim()
        if ($versionMarker -ne $Version) {
            return $false
        }

        $licenseMetadata = Get-Content -LiteralPath $runtimeLicenseMetadataPath -Raw | ConvertFrom-Json
        if ($licenseMetadata.schemaVersion -ne 2 -or
            $licenseMetadata.generatorPackage -ne "devextreme" -or
            $licenseMetadata.generatorPackageVersion -ne $Version) {
            return $false
        }
        $actualLicenseHash = Get-AssetSha256 $runtimeLicensePath
        if (([string]$licenseMetadata.sha256) -ne $actualLicenseHash) {
            return $false
        }

        $assetMetadataPath = Join-Path $vendorDirectory "devextreme-assets.meta.json"
        $assetMetadata = Get-Content -LiteralPath $assetMetadataPath -Raw | ConvertFrom-Json
        if (($assetMetadata.schemaVersion -lt 1 -or $assetMetadata.schemaVersion -gt 5) -or
            $assetMetadata.devExtremeVersion -ne $Version) {
            return $false
        }
        if ($assetMetadata.schemaVersion -ge 2 -and $assetMetadata.restoredPackageVersion -ne $Version) {
            return $false
        }
        if ($assetMetadata.schemaVersion -ge 3 -and $assetMetadata.lockedPackageVersion -ne $Version) {
            return $false
        }
        if ($assetMetadata.schemaVersion -ge 4 -and
            ($assetMetadata.authoritativeRuntimePackage -ne "devextreme" -or
             $assetMetadata.authoritativeRuntimePackageVersion -ne $Version)) {
            return $false
        }

        $copiedDevExtremePackage = Get-Content -LiteralPath (Join-Path $vendorDirectory "devextreme-dist\package.json") -Raw | ConvertFrom-Json
        $copiedSpreadsheetPackage = Get-Content -LiteralPath (Join-Path $vendorDirectory "devexpress-aspnetcore-spreadsheet\package.json") -Raw | ConvertFrom-Json
        if (([string]$copiedDevExtremePackage.version) -ne $Version -or
            ([string]$copiedSpreadsheetPackage.version) -ne $Version) {
            return $false
        }

        $assetChecks = @(
            @{ RelativePath = "devextreme-dist\js\dx.all.js"; ManifestPath = "devextreme-dist/js/dx.all.js" },
            @{ RelativePath = "devextreme-dist\css\dx.light.css"; ManifestPath = "devextreme-dist/css/dx.light.css" }
        )
        foreach ($assetCheck in $assetChecks) {
            $entries = @($assetMetadata.assets | Where-Object { $_.path -eq $assetCheck.ManifestPath })
            if ($entries.Count -ne 1) {
                return $false
            }
            $assetPath = Join-Path $vendorDirectory $assetCheck.RelativePath
            $assetFile = Get-Item -LiteralPath $assetPath
            if ([long]$entries[0].bytes -ne [long]$assetFile.Length) {
                return $false
            }
            $actualHash = Get-AssetSha256 $assetPath
            if (([string]$entries[0].sha256) -ne $actualHash) {
                return $false
            }
        }

        return $true
    }
    catch {
        Write-Host "PublisherStudio DevExpress asset preflight will reprovision because current-state validation failed: $($_.Exception.Message)" -ForegroundColor DarkYellow
        return $false
    }
}


$expectedDevExpressVersion = Resolve-ExpectedDevExpressVersion
if (-not (Test-Path -LiteralPath $packageJsonPath -PathType Leaf)) {
    throw "PublisherStudio package.json was not found: $packageJsonPath"
}
$packageJson = Get-Content -LiteralPath $packageJsonPath -Raw | ConvertFrom-Json
$runtimeVersion = [string]$packageJson.dependencies.devextreme
$devExtremeVersion = [string]$packageJson.dependencies.'devextreme-dist'
$spreadsheetVersion = [string]$packageJson.dependencies.'devexpress-aspnetcore-spreadsheet'
if ([string]::IsNullOrWhiteSpace($devExtremeVersion)) {
    throw "package.json does not define dependencies.devextreme-dist."
}
if ([string]::IsNullOrWhiteSpace($spreadsheetVersion)) {
    throw "package.json does not define dependencies.devexpress-aspnetcore-spreadsheet."
}
if ($runtimeVersion -ne $expectedDevExpressVersion -or $devExtremeVersion -ne $expectedDevExpressVersion -or $spreadsheetVersion -ne $expectedDevExpressVersion) {
    throw "PublisherStudio dependency versions are inconsistent. DevExpressVersion is $expectedDevExpressVersion, devextreme is $runtimeVersion, devextreme-dist is $devExtremeVersion, and devexpress-aspnetcore-spreadsheet is $spreadsheetVersion. Align these versions before provisioning."
}

if ($EnsureCurrent -and (Test-PreparedDevExpressAssetsCurrent -Version $expectedDevExpressVersion)) {
    Write-Host "PublisherStudio DevExpress browser assets are current for $expectedDevExpressVersion; provisioning is not required." -ForegroundColor DarkGreen
    return
}
if ($EnsureCurrent) {
    Write-Host "PublisherStudio DevExpress browser assets are missing, stale, or incomplete for $expectedDevExpressVersion; provisioning now." -ForegroundColor Cyan
}


function Remove-GeneratedPathWithRetry {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [int]$Attempts = 8
    )

    if (-not (Test-Path -LiteralPath $Path)) {
        return
    }

    $lastError = $null
    for ($attempt = 1; $attempt -le $Attempts; $attempt++) {
        try {
            Get-ChildItem -LiteralPath $Path -Force -Recurse -ErrorAction SilentlyContinue | ForEach-Object {
                try { $_.IsReadOnly = $false } catch { }
            }
            Remove-Item -LiteralPath $Path -Recurse -Force -ErrorAction Stop
            if (-not (Test-Path -LiteralPath $Path)) {
                return
            }
        }
        catch {
            $lastError = $_.Exception
        }

        Start-Sleep -Milliseconds (150 * $attempt)
    }

    if (Test-Path -LiteralPath $Path) {
        $parent = Split-Path -Parent $Path
        $leaf = Split-Path -Leaf $Path
        $stale = Join-Path $parent ($leaf + ".stale-" + [DateTime]::UtcNow.ToString("yyyyMMddHHmmssfff") + "-" + $PID)
        try {
            Rename-Item -LiteralPath $Path -NewName (Split-Path -Leaf $stale) -Force -ErrorAction Stop
            try {
                Remove-Item -LiteralPath $stale -Recurse -Force -ErrorAction SilentlyContinue
            }
            catch {
                # The renamed directory no longer participates in the live vendor path.
            }
            return
        }
        catch {
            $lastError = $_.Exception
        }
    }

    $message = if ($null -ne $lastError) { $lastError.Message } else { "unknown file-system error" }
    throw "Could not clear generated browser asset path '$Path'. Close PublisherStudio/browser/file-indexer handles that are locking the generated vendor folder, then retry. Last error: $message"
}


function Resolve-Executable {
    param(
        [Parameter(Mandatory = $true)][string[]]$CommandNames,
        [AllowEmptyCollection()][string[]]$CandidatePaths = @()
    )

    foreach ($commandName in $CommandNames) {
        $command = Get-Command $commandName -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($null -ne $command) {
            $commandPath = if (-not [string]::IsNullOrWhiteSpace([string]$command.Source)) { [string]$command.Source } else { [string]$command.Path }
            if (-not [string]::IsNullOrWhiteSpace($commandPath)) { return $commandPath }
        }
    }

    foreach ($candidate in @($CandidatePaths)) {
        if (-not [string]::IsNullOrWhiteSpace($candidate) -and (Test-Path -LiteralPath $candidate -PathType Leaf)) {
            return [IO.Path]::GetFullPath($candidate)
        }
    }

    return $null
}

$nodeRuntimeScript = Join-Path $root ([IO.Path]::Combine('build', 'NodeRuntime.Common.ps1'))
if (-not (Test-Path -LiteralPath $nodeRuntimeScript -PathType Leaf)) {
    throw "PublisherStudio Node.js runtime resolver is unavailable: $nodeRuntimeScript"
}
. $nodeRuntimeScript

$nodeCacheRoot = Get-PublisherStudioDocumentationToolCacheRoot -FallbackRoot (Join-Path $root ([IO.Path]::Combine('artifacts', '.documentation-tools')))
$nodeInfo = Resolve-PublisherStudioNodeRuntime `
    -CacheRoot $nodeCacheRoot `
    -Version '22.23.2' `
    -MinimumMajor 20 `
    -MaximumPreferredMajor 22 `
    -AllowProvisioning `
    -PreferCompatibleLts
if ($null -eq $nodeInfo -or [string]::IsNullOrWhiteSpace([string]$nodeInfo.Path)) {
    throw 'Node.js 20+ could not be resolved for PublisherStudio DevExpress asset preparation.'
}

$node = [string]$nodeInfo.Path
$nodeDirectory = Split-Path -Parent $node
$runningOnWindows = [bool](Get-PublisherStudioNodeHostDescriptor).RunningOnWindows
$npmAdjacentName = if ($runningOnWindows) { 'npm.cmd' } else { 'npm' }

$npmCandidates = @((Join-Path $nodeDirectory $npmAdjacentName))
if ($runningOnWindows) {
    if ($env:NVM_SYMLINK) {
        $npmCandidates += Join-Path $env:NVM_SYMLINK 'npm.cmd'
    }
    if ($env:APPDATA) {
        $npmCandidates += Join-Path $env:APPDATA ([IO.Path]::Combine('npm', 'npm.cmd'))
    }
}
else {
    $npmCandidates += @('/opt/homebrew/bin/npm', '/usr/local/bin/npm', '/usr/bin/npm')
}

$npm = Resolve-Executable -CommandNames @('npm', 'npm.cmd') -CandidatePaths $npmCandidates
Write-Host "PublisherStudio DevExpress Node.js preflight: using $($nodeInfo.Version) at '$node'." -ForegroundColor DarkGray

if (-not $node -or -not $npm) {
    throw @"
Node.js with npm was not found.

PublisherStudio uses Node.js only on developer/build machines to restore the local DevExpress browser files and generate the public DevExtreme runtime license used by standalone HTML exports. Installed applications remain fully offline and do not require Node.js.

PublisherStudio automatically resolves or provisions a verified Node.js 22 LTS runtime. The resolved Node distribution must also expose npm.

Re-run the release after verifying that the per-user PublisherStudio DocumentationTools cache is writable. On developer machines with a system Node installation, node and npm on PATH are also accepted.
"@
}

$nodeVersionText = (& $node --version).Trim()
if ($LASTEXITCODE -ne 0 -or $nodeVersionText -notmatch '^v(?<major>\d+)') {
    throw "Could not determine the Node.js version from '$node'."
}
if ([int]$Matches.major -lt 20) {
    throw "Node.js 20 or newer is required. Found $nodeVersionText at '$node'."
}


Write-Host "Node.js: $nodeVersionText" -ForegroundColor DarkGray
Write-Host "npm: $npm" -ForegroundColor DarkGray
Write-Host "DevExtreme: $devExtremeVersion" -ForegroundColor DarkGray

# Keep the currently published browser assets intact until a complete replacement has
# been prepared successfully. This prevents a failed restore/license step from leaving
# PublisherStudio without dx.all.js while an older runtime key still exists.
Push-Location $webDirectory
try {
    if (-not $SkipPackageRestore) {
        Write-Host "Restoring local DevExpress browser packages..." -ForegroundColor Cyan
        $lockFile = Join-Path $webDirectory "package-lock.json"
        if (Test-Path $lockFile) {
            # Windows PowerShell 5.1 ConvertFrom-Json rejects npm v3 lockfiles because
            # packages contains the legal empty-string root key. A checked-in Node helper
            # parses the lock from disk instead of sending JavaScript through `node -e`;
            # that avoids Windows PowerShell/native-command quote rewriting as well.
            $lockProbeModule = Join-Path $PSScriptRoot 'build/read-devexpress-lock-metadata.cjs'
            if (-not (Test-Path -LiteralPath $lockProbeModule -PathType Leaf)) {
                throw "DevExpress package-lock probe is missing: $lockProbeModule"
            }
            $lockProbeOutput = @(& $node $lockProbeModule $lockFile)
            if ($LASTEXITCODE -ne 0) {
                throw "Node.js could not parse package-lock.json while validating the DevExpress package pins."
            }
            $lockMetadata = (($lockProbeOutput -join [Environment]::NewLine) | ConvertFrom-Json)
            $lockedRuntime = $lockMetadata.runtime
            $lockedDevExtreme = $lockMetadata.devExtreme
            $lockedSpreadsheet = $lockMetadata.spreadsheet
            $lockNeedsRefresh = (
                $lockedRuntime.version -ne $runtimeVersion -or
                [string]::IsNullOrWhiteSpace([string]$lockedRuntime.integrity) -or
                $lockedDevExtreme.version -ne $devExtremeVersion -or
                $lockedSpreadsheet.version -ne $devExtremeVersion -or
                ([string]::IsNullOrWhiteSpace([string]$lockedDevExtreme.integrity) -and
                 [string]::IsNullOrWhiteSpace([string]$lockedDevExtreme.resolved)) -or
                ([string]::IsNullOrWhiteSpace([string]$lockedSpreadsheet.integrity) -and
                 [string]::IsNullOrWhiteSpace([string]$lockedSpreadsheet.resolved))
            )
            if ($lockNeedsRefresh) {
                Write-Host "Refreshing stale/incomplete npm lock metadata to exact DevExtreme $devExtremeVersion pins..." -ForegroundColor Cyan
                & $npm install --package-lock-only --legacy-peer-deps --no-audit --no-fund --ignore-scripts
                if ($LASTEXITCODE -ne 0) { throw "npm failed while refreshing the DevExpress package lock." }
            }
            & $npm ci --legacy-peer-deps --no-audit --no-fund
            $restoreCommand = "npm ci"
        }
        else {
            & $npm install --legacy-peer-deps --no-audit --no-fund
            $restoreCommand = "npm install"
        }
        if ($LASTEXITCODE -ne 0) {
            throw "$restoreCommand failed with exit code $LASTEXITCODE."
        }
    }

    New-Item -ItemType Directory -Path $vendorDirectory -Force | Out-Null
    New-Item -ItemType Directory -Path $licenseTempDirectory -Force | Out-Null

    $devExtremeSourceRoot = Join-Path $webDirectory "node_modules\devextreme"
    $resolvedPackageJsonPath = Join-Path $devExtremeSourceRoot "package.json"
    if (-not (Test-Path -LiteralPath $resolvedPackageJsonPath -PathType Leaf)) {
        throw "The restored devextreme@$runtimeVersion package is missing. Run npm ci or rerun without -SkipPackageRestore."
    }
    $resolvedPackageJson = Get-Content -LiteralPath $resolvedPackageJsonPath -Raw | ConvertFrom-Json
    if ($resolvedPackageJson.name -ne 'devextreme' -or $resolvedPackageJson.version -ne $runtimeVersion) {
        throw "Restored package is $($resolvedPackageJson.name)@$($resolvedPackageJson.version), but PublisherStudio requires devextreme@$runtimeVersion."
    }
    $licenseGeneratorPath = Join-Path $devExtremeSourceRoot "bin\devextreme-license.js"
    if (-not (Test-Path -LiteralPath $licenseGeneratorPath)) {
        throw "The exact devextreme@$devExtremeVersion package does not contain bin\devextreme-license.js."
    }

    # One exact devextreme package is authoritative for both the generated runtime key
    # and the browser runtime overlay copied by prepare-devexpress-assets.mjs.
    $env:PUBLISHERSTUDIO_DEVEXTREME_SOURCE_ROOT = $devExtremeSourceRoot

    Write-Host "Generating the public DevExtreme runtime license from devextreme@$devExtremeVersion..." -ForegroundColor Cyan
    Write-Host "The private DevExpress license remains on this build machine and is never copied into the application." -ForegroundColor DarkGray
    & $node $licenseGeneratorPath `
        --non-modular `
        --out $runtimeLicenseGeneratedPath `
        --force `
        --no-gitignore
    if ($LASTEXITCODE -ne 0) {
        throw @"
DevExtreme runtime-license generation failed with exit code $LASTEXITCODE.

Register a valid DevExpress license on this developer/build machine or provide it through the DevExpress_License environment variable, then run Prepare-DevExpressAssets.cmd again. Do not place the private DevExpress license directly in PublisherStudio or in an exported HTML file.

An existing generated runtime key was left untouched.
"@
    }

    if (-not (Test-Path -LiteralPath $runtimeLicenseGeneratedPath)) {
        throw "The DevExtreme license generator completed without creating '$runtimeLicenseGeneratedPath'."
    }
    $generatedLicenseSource = Get-Content $runtimeLicenseGeneratedPath -Raw
    if ($generatedLicenseSource -notmatch 'DevExpress\s*\.\s*config\s*\(' -or
        $generatedLicenseSource -notmatch 'licenseKey\s*:' -or
        $generatedLicenseSource -notmatch 'licenseKey\s*:\s*(["''`]).+?\1') {
        throw "The DevExtreme license generator produced an invalid or empty non-modular runtime file."
    }

    Write-Host "Copying DevExpress browser packages into wwwroot/vendor..." -ForegroundColor Cyan
    & $node $prepareModule
    if ($LASTEXITCODE -ne 0) {
        throw "DevExpress client-asset preparation failed with exit code $LASTEXITCODE."
    }

    # Only publish the newly generated key after the browser asset preparation succeeded.
    # The Node asset copier never guesses or owns this path.
    Remove-GeneratedPathWithRetry -Path $runtimeLicensePath
    Copy-Item -LiteralPath $runtimeLicenseGeneratedPath -Destination $runtimeLicensePath -Force

    $licenseHash = Get-AssetSha256 $runtimeLicensePath
    $licenseMetadata = [ordered]@{
        schemaVersion = 2
        generatorPackage = "devextreme"
        generatorPackageVersion = $devExtremeVersion
        generatedAtUtc = [DateTime]::UtcNow.ToString("o")
        sha256 = $licenseHash
    }
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText(
        $runtimeLicenseMetadataPath,
        (($licenseMetadata | ConvertTo-Json -Depth 4) + [Environment]::NewLine),
        $utf8NoBom)
    [System.IO.File]::WriteAllText($runtimeLicenseVersionPath, ($devExtremeVersion + [Environment]::NewLine), $utf8NoBom)
}
finally {
    if ($null -eq $previousDevExtremeSourceRoot) {
        Remove-Item Env:PUBLISHERSTUDIO_DEVEXTREME_SOURCE_ROOT -ErrorAction SilentlyContinue
    }
    else {
        $env:PUBLISHERSTUDIO_DEVEXTREME_SOURCE_ROOT = $previousDevExtremeSourceRoot
    }
    Remove-Item -LiteralPath $licenseTempDirectory -Recurse -Force -ErrorAction SilentlyContinue
    Pop-Location
}

$requiredAssets = @(
    "wwwroot\vendor\devexpress-aspnetcore-spreadsheet\dist\dx-aspnetcore-spreadsheet.js",
    "wwwroot\vendor\devexpress-aspnetcore-spreadsheet\dist\dx-aspnetcore-spreadsheet.css",
    "wwwroot\vendor\devextreme-dist\js\dx.all.js",
    "wwwroot\vendor\devextreme-dist\css\dx.light.css",
    "wwwroot\vendor\jquery\jquery.min.js",
    "wwwroot\vendor\devextreme-license.js",
    "wwwroot\vendor\devextreme-license.meta.json",
    "wwwroot\vendor\devextreme-license.version",
    "wwwroot\vendor\devextreme-assets.meta.json"
)
$missingAssets = @($requiredAssets | Where-Object { -not (Test-Path (Join-Path $webDirectory $_)) })
if ($missingAssets.Count -gt 0) {
    throw "DevExpress client assets are incomplete. Missing: $($missingAssets -join ', ')"
}

$metadata = Get-Content $runtimeLicenseMetadataPath -Raw | ConvertFrom-Json
$versionMarker = (Get-Content $runtimeLicenseVersionPath -Raw).Trim()
if ($metadata.schemaVersion -ne 2 -or
    $metadata.generatorPackage -ne "devextreme" -or
    $metadata.generatorPackageVersion -ne $devExtremeVersion -or
    $versionMarker -ne $devExtremeVersion) {
    throw "The generated runtime-key metadata does not match the exact devextreme@$devExtremeVersion generator package."
}
$actualLicenseHash = Get-AssetSha256 $runtimeLicensePath
if ($metadata.sha256 -ne $actualLicenseHash) {
    throw "The generated DevExtreme runtime-key hash does not match its preparation metadata."
}

$assetMetadataPath = Join-Path $vendorDirectory "devextreme-assets.meta.json"
$assetMetadata = Get-Content $assetMetadataPath -Raw | ConvertFrom-Json
if (($assetMetadata.schemaVersion -lt 1 -or $assetMetadata.schemaVersion -gt 5) -or $assetMetadata.devExtremeVersion -ne $devExtremeVersion) {
    throw "The DevExtreme client-asset metadata does not match DevExtreme $devExtremeVersion."
}

if ($assetMetadata.schemaVersion -ge 2 -and $assetMetadata.restoredPackageVersion -ne $devExtremeVersion) {
    throw "The restored DevExtreme lock version recorded in client-asset metadata does not match DevExtreme $devExtremeVersion."
}

if ($assetMetadata.schemaVersion -ge 3) {
    if ($assetMetadata.lockedPackageVersion -ne $devExtremeVersion) {
        throw "The DevExtreme package-lock version recorded in client-asset metadata does not match DevExtreme $devExtremeVersion."
    }
    if ([string]::IsNullOrWhiteSpace([string]$assetMetadata.lockedPackageIntegrity)) {
        if ($assetMetadata.schemaVersion -lt 5 -or $assetMetadata.lockVerification -ne "exact-version-resolved-url-plus-prepared-sha256") {
            throw "The DevExtreme client-asset metadata is missing both npm SRI and the exact-version/prepared-asset verification fallback."
        }
        Write-Host "The npm lock omits DevExtreme SRI; exact package versions, resolved package URLs and prepared asset SHA-256 values are authoritative." -ForegroundColor DarkGray
    }
}

if ($assetMetadata.schemaVersion -ge 4) {
    if ($assetMetadata.authoritativeRuntimePackage -ne "devextreme" -or
        $assetMetadata.authoritativeRuntimePackageVersion -ne $devExtremeVersion) {
        throw "The prepared browser runtime was not sourced from the exact devextreme@$devExtremeVersion package used by the license generator."
    }
}

$copiedPackageJsonPath = Join-Path $vendorDirectory "devextreme-dist\package.json"
if (-not (Test-Path -LiteralPath $copiedPackageJsonPath)) {
    throw "The copied DevExtreme package metadata is missing: $copiedPackageJsonPath"
}
$copiedPackageJson = Get-Content $copiedPackageJsonPath -Raw | ConvertFrom-Json
if ($copiedPackageJson.version -ne $devExtremeVersion) {
    Write-Warning "The copied devextreme-dist package.json reports $($copiedPackageJson.version), while the npm lock and prepared asset manifest target $devExtremeVersion. The lock integrity and asset SHA-256 values remain authoritative."
}

$expectedAssetEntries = @(
    @{ RelativePath = "devextreme-dist\js\dx.all.js"; ManifestPath = "devextreme-dist/js/dx.all.js" },
    @{ RelativePath = "devextreme-dist\css\dx.light.css"; ManifestPath = "devextreme-dist/css/dx.light.css" }
)
foreach ($expectedAsset in $expectedAssetEntries) {
    $entries = @($assetMetadata.assets | Where-Object { $_.path -eq $expectedAsset.ManifestPath })
    if ($entries.Count -ne 1) {
        throw "The DevExtreme client-asset metadata must contain exactly one entry for $($expectedAsset.ManifestPath)."
    }

    $assetPath = Join-Path $vendorDirectory $expectedAsset.RelativePath
    $assetFile = Get-Item -LiteralPath $assetPath
    if ([long]$entries[0].bytes -ne [long]$assetFile.Length) {
        throw "The DevExtreme client-asset size does not match its metadata: $($expectedAsset.ManifestPath)."
    }

    $actualHash = Get-AssetSha256 $assetPath
    if ($entries[0].sha256 -ne $actualHash) {
        throw "The DevExtreme client-asset hash does not match its metadata: $($expectedAsset.ManifestPath)."
    }
}

Write-Host "DevExpress client assets and the public runtime license are ready." -ForegroundColor Green
Write-Host "End-user installations remain self-contained and do not require Node.js, npm, npx, or a private DevExpress license." -ForegroundColor Green
