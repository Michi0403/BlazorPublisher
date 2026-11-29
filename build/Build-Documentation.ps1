param(
    [Parameter(Mandatory)][string]$RepositoryRoot,
    [Parameter(Mandatory)][string]$AssemblyPath,
    [Parameter(Mandatory)][string]$XmlDocumentationPath,
    [Parameter(Mandatory)][string]$Version,
    [string]$OutputWebRoot = "",
    [string]$DocumentationCacheRoot = "",
    [string]$PackagingTool = "",
    [switch]$RequirePdf,
    [switch]$DisablePdfToolProvisioning
)

$ErrorActionPreference = "Stop"
# Suppress PowerShell provider progress. Redirected recursive cleanup otherwise emits stale/asynchronous
# yellow "Removed X of Y" records that corrupt DocFX progress and can even report impossible totals.
$ProgressPreference = "SilentlyContinue"
Set-StrictMode -Version Latest

if (-not (Get-Command Get-FileHash -ErrorAction SilentlyContinue)) {
    Import-Module ([IO.Path]::Combine($PSHOME, 'Modules', 'Microsoft.PowerShell.Utility', 'Microsoft.PowerShell.Utility.psd1')) -ErrorAction Stop
}

$namespaceRepairScript = Join-Path $PSScriptRoot "Repair-DocfxNamespacePages.ps1"
if (-not (Test-Path -LiteralPath $namespaceRepairScript -PathType Leaf)) {
    throw "PublisherStudio DocFX namespace repair script was not found: $namespaceRepairScript"
}
. $namespaceRepairScript

$nodeRuntimeScript = Join-Path $PSScriptRoot "NodeRuntime.Common.ps1"
if (-not (Test-Path -LiteralPath $nodeRuntimeScript -PathType Leaf)) {
    throw "PublisherStudio cross-platform Node.js runtime helper was not found: $nodeRuntimeScript"
}
. $nodeRuntimeScript

function Set-Utf8TextFileIdempotent {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][AllowEmptyString()][string]$Content
    )

    $normalized = $Content.TrimEnd("`r", "`n") + [Environment]::NewLine
    if (Test-Path -LiteralPath $Path) {
        $existing = [IO.File]::ReadAllText($Path)
        if ($existing -ceq $normalized) { return }
    }

    [IO.File]::WriteAllText($Path, $normalized, [Text.UTF8Encoding]::new($false))
}


$RepositoryRoot = [IO.Path]::GetFullPath($RepositoryRoot)
$buildStorageScript = Join-Path $PSScriptRoot 'RepositoryBuildStorage.Common.ps1'
if (-not (Test-Path -LiteralPath $buildStorageScript -PathType Leaf)) { throw "Repository build-storage helper is missing: $buildStorageScript" }
. $buildStorageScript
$buildStorage = Initialize-Future2RepositoryBuildStorage -RepositoryRoot $RepositoryRoot -DocumentationCacheRoot $DocumentationCacheRoot
$AssemblyPath = [IO.Path]::GetFullPath($AssemblyPath)
$XmlDocumentationPath = [IO.Path]::GetFullPath($XmlDocumentationPath)
if (-not [string]::IsNullOrWhiteSpace($OutputWebRoot)) {
    $OutputWebRoot = [IO.Path]::GetFullPath($OutputWebRoot)
}
if ($RequirePdf -and [string]::IsNullOrWhiteSpace($PackagingTool)) {
    # MSBuild invokes documentation directly; the verified helper must be resolved by the
    # documentation entrypoint instead of requiring a user-run preparation command.
    $ensureHelper = Join-Path $PSScriptRoot 'Ensure-ReleasePackagingPackage.ps1'
    if (-not (Test-Path -LiteralPath $ensureHelper -PathType Leaf)) { throw "Documentation helper resolver is missing: $ensureHelper" }
    $resolved = @(& $ensureHelper -Version '1.1.2' -Configuration Release -PackageDirectory (Join-Path $RepositoryRoot 'packages'))
    if ($resolved.Count -ne 1 -or [string]::IsNullOrWhiteSpace([string]$resolved[0])) {
        throw "Documentation helper resolver returned $($resolved.Count) result(s); expected one verified DLL path."
    }
    $PackagingTool = [string]$resolved[0]
    Write-Host "PublisherStudio documentation resolved the managed PDF merger automatically: $PackagingTool"
}
if (-not [string]::IsNullOrWhiteSpace($PackagingTool)) {
    $PackagingTool = [IO.Path]::GetFullPath($PackagingTool)
    if (-not (Test-Path -LiteralPath $PackagingTool -PathType Leaf)) { throw "Release-packaging tool was not found: $PackagingTool" }
    if ($RequirePdf) {
        $packagingCapabilities = if ([IO.Path]::GetExtension($PackagingTool) -eq '.dll') {
            @(& dotnet $PackagingTool capabilities 2>$null)
        }
        else { @(& $PackagingTool capabilities 2>$null) }
        $packagingCapabilitiesExitCode = [int]$LASTEXITCODE
        if ($packagingCapabilitiesExitCode -ne 0 -or $packagingCapabilities -cnotcontains 'pdf-merge-input-list') {
            throw "Documentation PDF requires LocalGPT.ReleasePackaging with --input-list support (exit=$packagingCapabilitiesExitCode): $PackagingTool. Restore the matching verified release package before building."
        }
    }
}

Write-Host "PublisherStudio documentation input: repository=$RepositoryRoot; assembly=$AssemblyPath; xml=$XmlDocumentationPath; version=$Version"

$docsRoot = Join-Path $RepositoryRoot "docs"
$inputRoot = Join-Path $docsRoot "input"
$siteRoot = Join-Path $docsRoot "_site"
$apiRoot = Join-Path $docsRoot "api"
$sourceWebRoot = Join-Path $RepositoryRoot "src\PublisherStudio.Web\wwwroot\help-docs"
$configPath = Join-Path $docsRoot "docfx.json"
$tocPath = Join-Path $docsRoot "toc.yml"
$guideTocPath = Join-Path $docsRoot "guide\toc.yml"
$pdfTocPath = Join-Path $docsRoot "pdf\toc.yml"
$pdfCoverPath = Join-Path $docsRoot "pdf-cover.html"
$manifestPath = Join-Path $RepositoryRoot ".config\dotnet-tools.json"
$fallbackToolRoot = Join-Path $docsRoot ".tools"
$printBookParentRoot = Join-Path $docsRoot ".print-book"
$printBookRoot = Join-Path $printBookParentRoot ([Guid]::NewGuid().ToString('N'))
$printBookPath = Join-Path $printBookRoot "PublisherStudio-$Version-complete.html"
$pdfName = "PublisherStudio-$Version.pdf"
$pdfLinkStubPath = Join-Path $docsRoot $pdfName
$pdfLinkStubCreated = $false
$htmlPreflightValidated = $false
$websiteThemeAssetCount = 0
$warnings = [System.Collections.Generic.List[string]]::new()
$documentationMode = "static-fallback"
$pdfMode = "unavailable"
$toolSource = "unavailable"
$apiYamlCount = 0
$apiHtmlCount = 0
$apiNavigationGroupCount = 0
$apiNamespacePageCount = 0
$xmlCommentPolishCount = 0
$articleSourceCount = @(
    Get-ChildItem -LiteralPath $docsRoot -Filter "*.md" -File -Recurse -ErrorAction SilentlyContinue |
        Where-Object {
            $_.FullName -notlike "$apiRoot\*" -and
            $_.FullName -notlike "$inputRoot\*" -and
            $_.FullName -notlike "$siteRoot\*" -and
            $_.FullName -notlike "$fallbackToolRoot\*"
        }
).Count
$pdfFileSize = 0
$pdfGeneratedSourcePath = ""
$pdfCandidateCount = 0
$pdfRenderer = ""
$pdfSourcePageCount = 0
$minimumCompletePdfBytes = 1048576
$minimumNodeMajor = 20
$maximumPreferredNodeMajor = 22
$provisionedNodeVersion = "22.23.2"
$localApplicationData = [Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
$documentationToolCacheRoot = if (-not [string]::IsNullOrWhiteSpace($DocumentationCacheRoot)) {
    [IO.Path]::GetFullPath($DocumentationCacheRoot)
}
else {
    Get-PublisherStudioDocumentationToolCacheRoot -FallbackRoot $fallbackToolRoot
}
$playwrightBrowserRoot = Join-Path $documentationToolCacheRoot "ms-playwright-docfx-2.78.5"
$documentationLockRoot = Join-Path $documentationToolCacheRoot "locks"
$documentationLockPath = Join-Path $documentationLockRoot "PublisherStudio-documentation.lock"
$documentationWorkRoot = Join-Path (Join-Path $documentationToolCacheRoot "work") ([Guid]::NewGuid().ToString('N'))
$documentationPayloadCacheRoot = Join-Path $documentationToolCacheRoot "payload-cache/PublisherStudio"
$documentationCacheKey = ""
$documentationCacheEntryRoot = ""
$documentationCachedSiteRoot = ""
$documentationCachedPdfPath = ""
$documentationCacheManifestPath = ""
$documentationCacheManifestData = $null
$documentationHtmlCacheReused = $false
$sharedPdfLockStream = $null
$sharedDocumentationResourceLockStream = $null
$documentationCoreSucceeded = $false
$polishedXmlPath = Join-Path $documentationWorkRoot "PublisherStudio.Web.xml"
$documentationLockStream = $null
$nodeVersionUsed = ""
$nodeProvisioned = $false
# DocFX's PDF timeout is per navigation. Five minutes was too short on slower macOS hosts and
# caused valid long renders to fail at a single API page. Keep a 30-minute default everywhere;
# DOCFX_PDF_TIMEOUT can still override it explicitly for an operator/build machine.
$pdfTimeoutMilliseconds = 1800000
$pdfAccessibilityMode = "unavailable"
$pdfCompressionMode = "none"
$pdfBytesBeforeCompression = 0
$pdfCompressionSavedBytes = 0
$maximumBrowserPrintSourcePages = 1400
$configuredBrowserPageLimit = 0
if ([int]::TryParse([string]$env:FUTURE2_DOCUMENTATION_BROWSER_PDF_MAX_PAGES, [ref]$configuredBrowserPageLimit) -and $configuredBrowserPageLimit -gt 0) {
    $maximumBrowserPrintSourcePages = $configuredBrowserPageLimit
}
$browserPdfTimeoutMilliseconds = 480000
$configuredBrowserTimeout = 0
$browserPdfTimeoutExplicit = [int]::TryParse([string]$env:FUTURE2_DOCUMENTATION_BROWSER_PDF_TIMEOUT, [ref]$configuredBrowserTimeout) -and $configuredBrowserTimeout -gt 0
if ($browserPdfTimeoutExplicit) {
    $browserPdfTimeoutMilliseconds = $configuredBrowserTimeout
}
function Get-PublisherStudioDocumentationSystemMemoryBytes {
    $configuredBytes = 0L
    if ([long]::TryParse([string]$env:FUTURE2_DOCUMENTATION_SYSTEM_MEMORY_BYTES, [ref]$configuredBytes) -and $configuredBytes -gt 0) {
        return $configuredBytes
    }

    try {
        if ([Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::OSX)) {
            $value = [string](& /usr/sbin/sysctl -n hw.memsize 2>$null | Select-Object -First 1)
            $bytes = 0L
            if ([long]::TryParse($value.Trim(), [ref]$bytes) -and $bytes -gt 0) { return $bytes }
        }
        elseif ([Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Linux)) {
            $memInfo = Get-Content -LiteralPath '/proc/meminfo' -ErrorAction SilentlyContinue | Where-Object { $_ -match '^MemTotal:\s+(\d+)\s+kB' } | Select-Object -First 1
            if ($null -ne $memInfo -and [string]$memInfo -match '^MemTotal:\s+(\d+)\s+kB') { return ([long]$Matches[1] * 1024L) }
        }
        elseif ([Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Windows)) {
            $computerSystem = Get-CimInstance -ClassName Win32_ComputerSystem -ErrorAction SilentlyContinue | Select-Object -First 1
            if ($null -ne $computerSystem -and [long]$computerSystem.TotalPhysicalMemory -gt 0) { return [long]$computerSystem.TotalPhysicalMemory }
        }
    } catch { }

    try {
        $fallback = [long][GC]::GetGCMemoryInfo().TotalAvailableMemoryBytes
        if ($fallback -gt 0) { return $fallback }
    } catch { }
    return 0L
}

$documentationSystemMemoryBytes = Get-PublisherStudioDocumentationSystemMemoryBytes
$documentationSystemMemoryGiB = if ($documentationSystemMemoryBytes -gt 0) { [Math]::Round($documentationSystemMemoryBytes / 1GB, 1) } else { 0.0 }
$browserPdfChunkPages = 100
$browserJavaScriptHeapMb = 4096
$documentationNodeHeapMb = 4096
$docfxBuildMaxParallelism = 8
$documentationLowMemoryMode = $false
if ($documentationSystemMemoryBytes -gt 0) {
    if ($documentationSystemMemoryBytes -le 10GB) {
        $browserPdfChunkPages = 8
        $browserJavaScriptHeapMb = 768
        $documentationNodeHeapMb = 1024
        $docfxBuildMaxParallelism = 1
        $documentationLowMemoryMode = $true
    }
    elseif ($documentationSystemMemoryBytes -le 16GB) {
        $browserPdfChunkPages = 16
        $browserJavaScriptHeapMb = 1024
        $documentationNodeHeapMb = 1536
        $docfxBuildMaxParallelism = 2
        $documentationLowMemoryMode = $true
    }
    elseif ($documentationSystemMemoryBytes -le 24GB) {
        $browserPdfChunkPages = 32
        $browserJavaScriptHeapMb = 1536
        $documentationNodeHeapMb = 2048
        $docfxBuildMaxParallelism = 3
    }
    elseif ($documentationSystemMemoryBytes -le 32GB) {
        $browserPdfChunkPages = 50
        $browserJavaScriptHeapMb = 2048
        $documentationNodeHeapMb = 2048
        $docfxBuildMaxParallelism = 4
    }
    elseif ($documentationSystemMemoryBytes -le 48GB) {
        $browserPdfChunkPages = 75
        $browserJavaScriptHeapMb = 3072
        $documentationNodeHeapMb = 3072
        $docfxBuildMaxParallelism = 6
    }
    elseif ($documentationSystemMemoryBytes -le 96GB) {
        $browserPdfChunkPages = 100
        $browserJavaScriptHeapMb = 4096
        $documentationNodeHeapMb = 4096
        $docfxBuildMaxParallelism = 8
    }
    else {
        $browserPdfChunkPages = 120
        $browserJavaScriptHeapMb = 4096
        $documentationNodeHeapMb = 4096
        $docfxBuildMaxParallelism = 10
    }
}
# Windows workstations with 12-16 GB print 32-page parts reliably; larger tiers above are unchanged.
# FUTURE2_DOCUMENTATION_BROWSER_PDF_CHUNK_PAGES still overrides this choice.
if ([Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Windows) -and
    $documentationSystemMemoryBytes -gt 12GB -and $documentationSystemMemoryBytes -le 16GB) {
    $browserPdfChunkPages = 32
}
# Apple silicon workstations can use larger parts while low-memory Macs keep their original tier.
if ([Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::OSX) -and
    [Runtime.InteropServices.RuntimeInformation]::OSArchitecture -eq [Runtime.InteropServices.Architecture]::Arm64) {
    if ($documentationSystemMemoryBytes -ge 64GB) {
        $browserPdfChunkPages = [Math]::Max($browserPdfChunkPages, 100)
    }
    elseif ($documentationSystemMemoryBytes -ge 32GB) {
        $browserPdfChunkPages = [Math]::Max($browserPdfChunkPages, 75)
    }
}
if ([string]::Equals([string]$env:FUTURE2_DOCUMENTATION_LOW_MEMORY, '1', [StringComparison]::OrdinalIgnoreCase) -or
    [string]::Equals([string]$env:FUTURE2_DOCUMENTATION_LOW_MEMORY, 'true', [StringComparison]::OrdinalIgnoreCase)) {
    $documentationLowMemoryMode = $true
    $browserPdfChunkPages = [Math]::Min($browserPdfChunkPages, 8)
    $browserJavaScriptHeapMb = [Math]::Min($browserJavaScriptHeapMb, 768)
    $documentationNodeHeapMb = [Math]::Min($documentationNodeHeapMb, 1024)
    $docfxBuildMaxParallelism = 1
}
$configuredBrowserChunkPages = 0
if ([int]::TryParse([string]$env:FUTURE2_DOCUMENTATION_BROWSER_PDF_CHUNK_PAGES, [ref]$configuredBrowserChunkPages) -and $configuredBrowserChunkPages -ge 5) {
    $browserPdfChunkPages = [Math]::Min(250, $configuredBrowserChunkPages)
}
$configuredBrowserHeapMb = 0
if ([int]::TryParse([string]$env:FUTURE2_DOCUMENTATION_BROWSER_JS_HEAP_MB, [ref]$configuredBrowserHeapMb) -and $configuredBrowserHeapMb -ge 256) {
    $browserJavaScriptHeapMb = [Math]::Min(8192, $configuredBrowserHeapMb)
}
$configuredNodeHeapMb = 0
if ([int]::TryParse([string]$env:FUTURE2_DOCUMENTATION_NODE_HEAP_MB, [ref]$configuredNodeHeapMb) -and $configuredNodeHeapMb -ge 256) {
    $documentationNodeHeapMb = [Math]::Min(8192, $configuredNodeHeapMb)
}
$configuredDocfxParallelism = 0
if ([int]::TryParse([string]$env:FUTURE2_DOCUMENTATION_DOCFX_MAX_PARALLELISM, [ref]$configuredDocfxParallelism) -and $configuredDocfxParallelism -ge 1) {
    $docfxBuildMaxParallelism = [Math]::Min(32, $configuredDocfxParallelism)
}
# Constrained hosts must fail a sick browser quickly enough to recycle it rather than spending
# many minutes inside one chunk. An operator-supplied timeout remains authoritative.
if ($documentationLowMemoryMode -and -not $browserPdfTimeoutExplicit) {
    $browserPdfTimeoutMilliseconds = [Math]::Min($browserPdfTimeoutMilliseconds, 90000)
}
$browserPdfPostRenderStabilityMilliseconds = if ($documentationLowMemoryMode) { 15000 } else { 180000 }
$browserPdfChunkRetries = if ($documentationLowMemoryMode) { 1 } else { 1 }
$configuredBrowserChunkRetries = 0
if ([int]::TryParse([string]$env:FUTURE2_DOCUMENTATION_BROWSER_PDF_CHUNK_RETRIES, [ref]$configuredBrowserChunkRetries) -and $configuredBrowserChunkRetries -ge 0) {
    $browserPdfChunkRetries = [Math]::Min(5, $configuredBrowserChunkRetries)
}
$monolithicPdfFallbackOverride = [string]::Equals([string]$env:FUTURE2_DOCUMENTATION_ALLOW_MONOLITHIC_PDF_FALLBACK, '1', [StringComparison]::OrdinalIgnoreCase) -or
    [string]::Equals([string]$env:FUTURE2_DOCUMENTATION_ALLOW_MONOLITHIC_PDF_FALLBACK, 'true', [StringComparison]::OrdinalIgnoreCase)
$allowMonolithicPdfFallback = (-not $documentationLowMemoryMode) -or $monolithicPdfFallbackOverride
$documentationSerializeHeavyStages = $documentationLowMemoryMode -or
    [string]::Equals([string]$env:FUTURE2_DOCUMENTATION_SERIALIZE_HEAVY_STAGES, '1', [StringComparison]::OrdinalIgnoreCase) -or
    [string]::Equals([string]$env:FUTURE2_DOCUMENTATION_SERIALIZE_HEAVY_STAGES, 'true', [StringComparison]::OrdinalIgnoreCase)
if ($documentationSystemMemoryGiB -gt 0) {
    Write-Host ("PublisherStudio documentation memory policy: {0:n1} GiB system RAM -> {1} PDF page(s)/chunk, Chromium JS heap {2} MiB, Node heap {3} MiB, DocFX max parallelism {4}, browser timeout {5} ms, chunk retries {6}. Low-memory mode={7}; monolithic fallback={8}." -f $documentationSystemMemoryGiB,$browserPdfChunkPages,$browserJavaScriptHeapMb,$documentationNodeHeapMb,$docfxBuildMaxParallelism,$browserPdfTimeoutMilliseconds,$browserPdfChunkRetries,$documentationLowMemoryMode,$allowMonolithicPdfFallback) -ForegroundColor DarkCyan
}
$pdfCompressionTriggerBytes = 134217728L
# A standalone handbook larger than 256 MiB is already too large for a sane desktop-app release.
# The PDF is embedded for offline help, so a pathological handbook would directly bloat every self-contained package.
$maximumSanePdfBytes = 268435456L
$configuredPdfMaxBytes = 0L
if ([long]::TryParse([string]$env:FUTURE2_DOCUMENTATION_PDF_MAX_BYTES, [ref]$configuredPdfMaxBytes) -and $configuredPdfMaxBytes -gt 0) {
    $maximumSanePdfBytes = $configuredPdfMaxBytes
}

if (-not (Test-Path -LiteralPath $AssemblyPath)) { throw "Documentation assembly was not found: $AssemblyPath" }
if (-not (Test-Path -LiteralPath $XmlDocumentationPath)) { throw "XML documentation file was not found: $XmlDocumentationPath" }
if (-not (Test-Path -LiteralPath $docsRoot)) { throw "Documentation source directory was not found: $docsRoot" }

function ConvertTo-PublisherStudioXmlText {
    param([AllowNull()][object]$Node)
    if ($null -eq $Node) { return "" }
    $text = [string]$Node.InnerText
    return ([regex]::Replace($text, '\s+', ' ')).Trim()
}

function Remove-PublisherStudioTemporaryPath {
    param(
        [AllowEmptyString()][string]$Path,
        [ValidateRange(1, 20)][int]$Attempts = 5,
        [ValidateRange(0, 5000)][int]$DelayMilliseconds = 200
    )

    if ([string]::IsNullOrWhiteSpace($Path)) { return }

    for ($attempt = 1; $attempt -le $Attempts; $attempt++) {
        try {
            if (-not (Test-Path -LiteralPath $Path)) { return }
            Remove-Item -LiteralPath $Path -Recurse -Force -ErrorAction Stop
            return
        }
        catch {
            # Chromium may continue retiring files in its temporary profile for a moment after the
            # headless parent process exits. A path that disappeared during enumeration is already
            # clean and must never turn an otherwise successful documentation build into a failure.
            if (-not (Test-Path -LiteralPath $Path)) { return }
            if ($attempt -lt $Attempts) {
                Start-Sleep -Milliseconds $DelayMilliseconds
                continue
            }

            Write-Warning "Temporary documentation cleanup could not remove '$Path': $($_.Exception.Message)"
            return
        }
    }
}

function Remove-PublisherStudioStaleVersionedPdfs {
    param(
        [Parameter(Mandatory = $true)][string]$Root,
        [Parameter(Mandatory = $true)][string]$ExpectedPdfName
    )

    if (-not (Test-Path -LiteralPath $Root -PathType Container)) { return }
    $stalePdfs = @(Get-ChildItem -LiteralPath $Root -File -Filter 'PublisherStudio-*.pdf' -ErrorAction SilentlyContinue |
        Where-Object { -not [string]::Equals($_.Name, $ExpectedPdfName, [StringComparison]::OrdinalIgnoreCase) })
    foreach ($stalePdf in $stalePdfs) {
        $removed = $false
        $lastError = $null
        for ($attempt = 1; $attempt -le 5 -and -not $removed; $attempt++) {
            try {
                Remove-Item -LiteralPath $stalePdf.FullName -Force -ErrorAction Stop
                $removed = -not (Test-Path -LiteralPath $stalePdf.FullName -PathType Leaf)
            }
            catch {
                $lastError = $_.Exception
                if ($attempt -lt 5) { Start-Sleep -Milliseconds (150 * $attempt) }
            }
        }
        if (-not $removed) {
            $detail = if ($null -eq $lastError) { 'unknown file-system failure' } else { $lastError.Message }
            throw "Could not remove stale generated PublisherStudio documentation PDF '$($stalePdf.FullName)': $detail. Architectural repair: close any process holding the generated help-docs PDF and rerun the build; do not retain multiple versioned PDFs in one generated documentation root."
        }
        Write-Host "Pruned stale generated PublisherStudio documentation PDF $($stalePdf.Name)." -ForegroundColor DarkCyan
    }
}

function Get-PublisherStudioDocumentationCacheKey {
    param(
        [Parameter(Mandatory)][string]$Assembly,
        [Parameter(Mandatory)][string]$Xml,
        [Parameter(Mandatory)][string]$Docs,
        [Parameter(Mandatory)][string]$VersionValue
    )

    $parts = [System.Collections.Generic.List[string]]::new()
    $parts.Add("schema=3")
    $parts.Add("product=PublisherStudio")
    $parts.Add("version=$VersionValue")
    foreach ($inputFile in @($Assembly, $Xml, $PSCommandPath, (Join-Path $RepositoryRoot 'build/Assert-MermaidLayout.ps1'))) {
        if (-not (Test-Path -LiteralPath $inputFile -PathType Leaf)) { throw "Documentation cache input is missing: $inputFile" }
        $parts.Add(([IO.Path]::GetFileName($inputFile) + "=" + (Get-FileHash -LiteralPath $inputFile -Algorithm SHA256).Hash))
    }

    $cacheExtensions = @('.md','.yml','.yaml','.json','.html','.css','.js','.svg','.png','.ico','.csproj','.txt')
    foreach ($file in Get-ChildItem -LiteralPath $Docs -File -Recurse -Force -ErrorAction SilentlyContinue | Sort-Object FullName) {
        $relative = $file.FullName.Substring($Docs.Length).TrimStart([char[]]"\/").Replace('\','/')
        if ($relative -match '^(api|input|_site|\.tools|\.print-book|internal-notes)(/|$)') { continue }
        if ($cacheExtensions -notcontains $file.Extension.ToLowerInvariant()) { continue }
        $parts.Add(("docs/" + $relative + "=" + (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash))
    }

    $repairScript = Join-Path $RepositoryRoot "build/Repair-DocfxNamespacePages.ps1"
    if (Test-Path -LiteralPath $repairScript -PathType Leaf) {
        $parts.Add(("Repair-DocfxNamespacePages.ps1=" + (Get-FileHash -LiteralPath $repairScript -Algorithm SHA256).Hash))
    }

    $payload = [Text.Encoding]::UTF8.GetBytes(($parts -join "`n"))
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $hash = $sha.ComputeHash($payload)
        return ([BitConverter]::ToString($hash)).Replace('-', '').ToLowerInvariant()
    }
    finally {
        $sha.Dispose()
    }
}

function Restore-PublisherStudioDocumentationHtmlCache {
    param(
        [Parameter(Mandatory)][string]$CacheEntryRoot,
        [Parameter(Mandatory)][string]$CacheSiteRoot,
        [Parameter(Mandatory)][string]$ManifestPath,
        [Parameter(Mandatory)][string]$DestinationSiteRoot,
        [Parameter(Mandatory)][string]$ExpectedKey,
        [Parameter(Mandatory)][string]$ExpectedVersion
    )

    if (-not (Test-Path -LiteralPath $ManifestPath -PathType Leaf) -or -not (Test-Path -LiteralPath $CacheSiteRoot -PathType Container)) { return $null }
    try {
        $manifest = Get-Content -LiteralPath $ManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
        if (-not [string]::Equals([string]$manifest.cacheKey, $ExpectedKey, [StringComparison]::Ordinal) -or
            -not [string]::Equals([string]$manifest.version, $ExpectedVersion, [StringComparison]::Ordinal)) {
            return $null
        }
        if (-not (Test-Path -LiteralPath (Join-Path $CacheSiteRoot 'index.html') -PathType Leaf) -or
            -not (Test-Path -LiteralPath (Join-Path $CacheSiteRoot 'api/index.html') -PathType Leaf)) {
            return $null
        }
        $cachedApiHtmlCount = @(Get-ChildItem -LiteralPath (Join-Path $CacheSiteRoot 'api') -Filter '*.html' -File -Recurse -ErrorAction SilentlyContinue).Count
        if ($cachedApiHtmlCount -le 1) { return $null }

        Remove-PublisherStudioTemporaryPath -Path $DestinationSiteRoot -Attempts 8 -DelayMilliseconds 250
        New-Item -ItemType Directory -Path $DestinationSiteRoot -Force | Out-Null
        foreach ($entry in Get-ChildItem -LiteralPath $CacheSiteRoot -Force) {
            Copy-Item -LiteralPath $entry.FullName -Destination (Join-Path $DestinationSiteRoot $entry.Name) -Recurse -Force
        }
        Write-Host "Reused durable PublisherStudio DocFX HTML cache $ExpectedKey; bin/obj cleanup does not remove this cache." -ForegroundColor Green
        return $manifest
    }
    catch {
        Write-Warning "Ignoring invalid PublisherStudio documentation cache '$CacheEntryRoot': $($_.Exception.Message)"
        return $null
    }
}

function Save-PublisherStudioDocumentationHtmlCache {
    param(
        [Parameter(Mandatory)][string]$CacheEntryRoot,
        [Parameter(Mandatory)][string]$SiteRoot,
        [Parameter(Mandatory)][System.Collections.IDictionary]$Manifest
    )

    $parent = Split-Path -Parent $CacheEntryRoot
    New-Item -ItemType Directory -Path $parent -Force | Out-Null
    $temporary = "$CacheEntryRoot.tmp.$([Guid]::NewGuid().ToString('N'))"
    Remove-PublisherStudioTemporaryPath -Path $temporary -Attempts 4 -DelayMilliseconds 100
    New-Item -ItemType Directory -Path (Join-Path $temporary 'site') -Force | Out-Null
    try {
        foreach ($entry in Get-ChildItem -LiteralPath $SiteRoot -Force) {
            Copy-Item -LiteralPath $entry.FullName -Destination (Join-Path (Join-Path $temporary 'site') $entry.Name) -Recurse -Force
        }
        $Manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $temporary 'manifest.json') -Encoding utf8
        Remove-PublisherStudioTemporaryPath -Path $CacheEntryRoot -Attempts 8 -DelayMilliseconds 250
        Move-Item -LiteralPath $temporary -Destination $CacheEntryRoot
    }
    finally {
        if (Test-Path -LiteralPath $temporary) { Remove-PublisherStudioTemporaryPath -Path $temporary -Attempts 4 -DelayMilliseconds 100 }
    }
}

function Save-PublisherStudioDocumentationPdfCache {
    param(
        [Parameter(Mandatory)][string]$CacheEntryRoot,
        [Parameter(Mandatory)][string]$PdfPath,
        [Parameter(Mandatory)][string]$PdfName,
        [Parameter(Mandatory)][string]$PdfMode,
        [Parameter(Mandatory)][string]$PdfAccessibilityMode,
        [Parameter(Mandatory)][string]$PdfRenderer,
        [Parameter(Mandatory)][int]$PdfSourcePageCount,
        [Parameter(Mandatory)][long]$PdfBytes
    )

    $manifestPath = Join-Path $CacheEntryRoot 'manifest.json'
    if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) { return }
    Copy-Item -LiteralPath $PdfPath -Destination (Join-Path $CacheEntryRoot $PdfName) -Force
    $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $manifest | Add-Member -NotePropertyName pdfMode -NotePropertyValue $PdfMode -Force
    $manifest | Add-Member -NotePropertyName pdfAccessibilityMode -NotePropertyValue $PdfAccessibilityMode -Force
    $manifest | Add-Member -NotePropertyName pdfRenderer -NotePropertyValue $PdfRenderer -Force
    $manifest | Add-Member -NotePropertyName pdfSourcePageCount -NotePropertyValue $PdfSourcePageCount -Force
    $manifest | Add-Member -NotePropertyName pdfBytes -NotePropertyValue $PdfBytes -Force
    $manifest | Add-Member -NotePropertyName pdfCachedAtUtc -NotePropertyValue ([DateTime]::UtcNow.ToString('O')) -Force
    $manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $manifestPath -Encoding utf8
}

function Enter-PublisherStudioSharedDocumentationResourceLock {
    $lockPath = Join-Path ([IO.Path]::GetTempPath()) 'future2-localgpt-publisherstudio-documentation-heavy.lock'
    $waitingMessageWritten = $false
    while ($true) {
        try {
            return [IO.File]::Open($lockPath, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
        }
        catch [IO.IOException] {
            if (-not $waitingMessageWritten) {
                Write-Host "Another LocalGPT/PublisherStudio heavyweight documentation stage is active. Waiting to protect this memory-constrained host." -ForegroundColor DarkCyan
                $waitingMessageWritten = $true
            }
            Start-Sleep -Seconds 2
        }
    }
}

function Enter-PublisherStudioSharedPdfLock {
    $lockPath = Join-Path ([IO.Path]::GetTempPath()) 'localgpt-publisherstudio-docfx-pdf.lock'
    $waitingMessageWritten = $false
    while ($true) {
        try {
            return [IO.File]::Open($lockPath, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
        }
        catch [IO.IOException] {
            if (-not $waitingMessageWritten) {
                Write-Host "Another LocalGPT/PublisherStudio PDF render is active. Waiting so the two DocFX/Chromium jobs do not compete for the same machine." -ForegroundColor DarkCyan
                $waitingMessageWritten = $true
            }
            Start-Sleep -Seconds 2
        }
    }
}

function ConvertTo-PublisherStudioHtml {
    param([AllowEmptyString()][string]$Text)
    return [System.Net.WebUtility]::HtmlEncode($Text)
}


function Convert-PublisherStudioDocumentationSentence {
    param([AllowEmptyString()][string]$Text)

    if ([string]::IsNullOrWhiteSpace($Text)) { return $Text }
    $leading = [regex]::Match($Text, '^\s*').Value
    $trailing = [regex]::Match($Text, '\s*$').Value
    $sentence = [regex]::Replace($Text.Trim(), '\s+', ' ')

    $sentence = [regex]::Replace($sentence, '(?i)\bwhether or not\b', 'whether')
    $sentence = [regex]::Replace($sentence, '(?i)\bin order to\b', 'to')
    $sentence = [regex]::Replace($sentence, '(?i)\breturns back\b', 'returns')
    $sentence = [regex]::Replace($sentence, '(?i)\butilizes\b', 'uses')
    $sentence = [regex]::Replace($sentence, '(?i)\bprovides the ability to\b', 'allows callers to')
    $sentence = [regex]::Replace($sentence, '(?i)\bcurrently existing\b', 'existing')

    if ($sentence -match '^(gets|sets|represents|provides|contains|creates|returns|configures|invokes|validates|records|describes|indicates|determines|initializes|loads|saves|updates|deletes|adds|removes|builds|executes|converts|parses|formats|resolves|checks|stores|reads|writes|tracks|maps|ensures|specifies|defines)\b') {
        $sentence = $sentence.Substring(0, 1).ToUpperInvariant() + $sentence.Substring(1)
    }

    if ($sentence.Length -gt 2 -and
        $sentence -notmatch '[.!?…:;\)\]\}]$' -and
        $sentence -notmatch '^[A-Za-z_][A-Za-z0-9_.<>`]*$') {
        $sentence += '.'
    }

    return $leading + $sentence + $trailing
}

function Write-PublisherStudioPolishedXmlDocumentation {
    param(
        [Parameter(Mandatory)][string]$SourcePath,
        [Parameter(Mandatory)][string]$DestinationPath
    )

    [xml]$document = Get-Content -LiteralPath $SourcePath -Raw -Encoding UTF8
    $polishedCount = 0
    $nodes = @($document.SelectNodes('/doc/members/member/summary | /doc/members/member/remarks | /doc/members/member/returns | /doc/members/member/value | /doc/members/member/param | /doc/members/member/typeparam | /doc/members/member/exception'))
    foreach ($node in $nodes) {
        # Complex XML comments retain their authored structure. Simple prose-only comments receive
        # conservative grammar normalization without changing identifiers, links, examples or code.
        if ($node.ChildNodes.Count -ne 1 -or
            ($node.FirstChild.NodeType -ne [Xml.XmlNodeType]::Text -and $node.FirstChild.NodeType -ne [Xml.XmlNodeType]::CDATA)) {
            continue
        }

        $before = [string]$node.FirstChild.Value
        $after = Convert-PublisherStudioDocumentationSentence -Text $before
        if ([string]::Equals($before, $after, [StringComparison]::Ordinal)) { continue }
        $node.FirstChild.Value = $after
        $polishedCount++
    }

    $settings = [Xml.XmlWriterSettings]::new()
    $settings.Encoding = [Text.UTF8Encoding]::new($false)
    $settings.Indent = $true
    $settings.NewLineHandling = [Xml.NewLineHandling]::Entitize
    $writer = [Xml.XmlWriter]::Create($DestinationPath, $settings)
    try { $document.Save($writer) }
    finally { $writer.Dispose() }
    return $polishedCount
}

function Get-PublisherStudioHtmlPage {
    param(
        [Parameter(Mandatory)][string]$Title,
        [Parameter(Mandatory)][string]$Body,
        [string]$RelativePrefix = ""
    )
    $safeTitle = ConvertTo-PublisherStudioHtml $Title
    return @"
<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8" />
<meta name="viewport" content="width=device-width, initial-scale=1" />
<title>$safeTitle</title>
<link rel="stylesheet" href="${RelativePrefix}styles.css" />
</head>
<body>
<header><a href="${RelativePrefix}index.html">PublisherStudio $Version documentation</a></header>
<main>$Body</main>
<footer>Generated $([DateTime]::UtcNow.ToString("u")) · PublisherStudio $Version</footer>
</body>
</html>
"@
}

function Convert-PublisherStudioMarkdownToHtml {
    param([Parameter(Mandatory)][string]$Markdown)
    $lines = @($Markdown -split '\r?\n')
    $html = [System.Collections.Generic.List[string]]::new()
    $inCode = $false
    $inList = $false
    foreach ($line in $lines) {
        if ($line.Trim().StartsWith('```')) {
            if ($inList) { $html.Add("</ul>"); $inList = $false }
            if ($inCode) { $html.Add("</code></pre>"); $inCode = $false }
            else { $html.Add("<pre><code>"); $inCode = $true }
            continue
        }
        $encoded = ConvertTo-PublisherStudioHtml $line
        if ($inCode) { $html.Add($encoded); continue }
        if ($line -match '^(#{1,4})\s+(.+)$') {
            if ($inList) { $html.Add("</ul>"); $inList = $false }
            $level = $matches[1].Length
            $html.Add("<h$level>$(ConvertTo-PublisherStudioHtml $matches[2])</h$level>")
        }
        elseif ($line -match '^\s*[-*]\s+(.+)$') {
            if (-not $inList) { $html.Add("<ul>"); $inList = $true }
            $html.Add("<li>$(ConvertTo-PublisherStudioHtml $matches[1])</li>")
        }
        elseif ([string]::IsNullOrWhiteSpace($line)) {
            if ($inList) { $html.Add("</ul>"); $inList = $false }
        }
        else {
            if ($inList) { $html.Add("</ul>"); $inList = $false }
            $html.Add("<p>$encoded</p>")
        }
    }
    if ($inList) { $html.Add("</ul>") }
    if ($inCode) { $html.Add("</code></pre>") }
    return ($html -join [Environment]::NewLine)
}

function New-PublisherStudioStaticDocumentation {
    param(
        [Parameter(Mandatory)][string]$XmlPath,
        [Parameter(Mandatory)][string]$Destination
    )

    Remove-Item -LiteralPath $Destination -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Path $Destination -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $Destination "articles") -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $Destination "api") -Force | Out-Null

    $styles = @"
:root { color-scheme: dark; --bg: #1f1f1f; --panel: #303030; --text: #f4f4f4; --muted: #b4b4bd; --accent: #c22cf2; --line: #505058; }
* { box-sizing: border-box; }
body { margin: 0; background: var(--bg); color: var(--text); font: 16px/1.55 system-ui, "Segoe UI", sans-serif; }
header, footer { padding: 1rem 3vw; background: #171717; border-bottom: 1px solid var(--line); }
footer { border-top: 1px solid var(--line); border-bottom: 0; color: var(--muted); }
main { max-width: 1500px; margin: auto; padding: 2rem 3vw; }
a { color: #e48cff; }
section, .card { background: var(--panel); border: 1px solid var(--line); border-radius: .8rem; padding: 1rem; margin: 1rem 0; }
pre { white-space: pre-wrap; overflow-wrap: anywhere; background: #18181b; padding: 1rem; border-radius: .5rem; }
code { overflow-wrap: anywhere; }
table { width: 100%; border-collapse: collapse; }
td, th { padding: .55rem; border-bottom: 1px solid var(--line); text-align: left; }
.grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(260px, 1fr)); gap: 1rem; }
.muted { color: var(--muted); }
"@
    Set-Content -LiteralPath (Join-Path $Destination "styles.css") -Value $styles -Encoding utf8

    [xml]$xml = Get-Content -LiteralPath $XmlPath -Raw -Encoding UTF8
    $members = @($xml.SelectNodes("/doc/members/member"))
    $types = @($members | Where-Object { $_.GetAttribute("name") -like 'T:*' } | Sort-Object { $_.GetAttribute("name") })
    $apiLinks = [System.Collections.Generic.List[string]]::new()
    $typeIndex = 0
    foreach ($type in $types) {
        $typeIndex++
        $typeName = $type.GetAttribute("name").Substring(2)
        $fileName = "type-{0:D5}.html" -f $typeIndex
        $summary = ConvertTo-PublisherStudioXmlText ($type.SelectSingleNode("summary"))
        $prefixes = @("M:$typeName.", "P:$typeName.", "F:$typeName.", "E:$typeName.")
        $owned = @($members | Where-Object {
            $memberName = $_.GetAttribute("name")
            @($prefixes | Where-Object { $memberName.StartsWith($_, [StringComparison]::Ordinal) }).Count -gt 0
        } | Sort-Object { $_.GetAttribute("name") })
        $rows = [System.Collections.Generic.List[string]]::new()
        foreach ($member in $owned) {
            $memberName = ConvertTo-PublisherStudioHtml ($member.GetAttribute("name"))
            $memberSummary = ConvertTo-PublisherStudioHtml (ConvertTo-PublisherStudioXmlText ($member.SelectSingleNode("summary")))
            $returns = ConvertTo-PublisherStudioHtml (ConvertTo-PublisherStudioXmlText ($member.SelectSingleNode("returns")))
            $parameters = @($member.SelectNodes("param"))
            $parameterText = if ($parameters.Count -gt 0) {
                (@($parameters | ForEach-Object { "<li><code>$(ConvertTo-PublisherStudioHtml ($_.GetAttribute('name')))</code>: $(ConvertTo-PublisherStudioHtml (ConvertTo-PublisherStudioXmlText $_))</li>" }) -join "")
            } else { "" }
            $detail = if ($parameterText) { "<ul>$parameterText</ul>" } else { "" }
            if ($returns) { $detail += "<p><strong>Returns:</strong> $returns</p>" }
            $rows.Add("<tr><td><code>$memberName</code></td><td>$memberSummary$detail</td></tr>")
        }
        $body = "<h1><code>$(ConvertTo-PublisherStudioHtml $typeName)</code></h1><p>$([System.Net.WebUtility]::HtmlEncode($summary))</p><table><thead><tr><th>Member</th><th>Documentation</th></tr></thead><tbody>$($rows -join '')</tbody></table>"
        Set-Content -LiteralPath (Join-Path $Destination "api\$fileName") -Value (Get-PublisherStudioHtmlPage -Title $typeName -Body $body -RelativePrefix "../") -Encoding utf8
        $apiLinks.Add("<li><a href=`"$fileName`">$(ConvertTo-PublisherStudioHtml $typeName)</a></li>")
    }
    $apiBody = "<h1>API reference</h1><p class=`"muted`">$($types.Count) documented types and $($members.Count) compiler XML members.</p><ul>$($apiLinks -join '')</ul>"
    Set-Content -LiteralPath (Join-Path $Destination "api\index.html") -Value (Get-PublisherStudioHtmlPage -Title "API reference" -Body $apiBody -RelativePrefix "../") -Encoding utf8

    $articleLinks = [System.Collections.Generic.List[string]]::new()
    $articleIndex = 0
    $articleFiles = @(
        Get-ChildItem -LiteralPath $docsRoot -Filter "*.md" -File -Recurse -ErrorAction SilentlyContinue |
            Where-Object {
                $_.FullName -ne (Join-Path $docsRoot "index.md") -and
                $_.FullName -notlike "$apiRoot\*" -and
                $_.FullName -notlike "$inputRoot\*" -and
                $_.FullName -notlike "$siteRoot\*" -and
                $_.FullName -notlike "$fallbackToolRoot\*"
            } |
            Sort-Object FullName
    )
    foreach ($article in $articleFiles) {
        $articleIndex++
        $name = [IO.Path]::GetFileNameWithoutExtension($article.Name)
        $target = "article-{0:D3}.html" -f $articleIndex
        $markdown = Get-Content -LiteralPath $article.FullName -Raw -Encoding UTF8
        $body = Convert-PublisherStudioMarkdownToHtml $markdown
        Set-Content -LiteralPath (Join-Path $Destination "articles\$target") -Value (Get-PublisherStudioHtmlPage -Title $name -Body $body -RelativePrefix "../") -Encoding utf8
        $articleLinks.Add("<article class=`"card`"><h2><a href=`"articles/$target`">$(ConvertTo-PublisherStudioHtml $name)</a></h2></article>")
    }

    $indexBody = @"
<h1>PublisherStudio $Version documentation</h1>
<p>This site was generated from maintained articles and compiler XML comments. DocFX was unavailable or rejected the current metadata graph, so PublisherStudio published its deterministic static fallback instead.</p>
<section><h2>Documentation chapters</h2><div class="grid">$($articleLinks -join '')</div></section>
<section><h2>API reference</h2><p><a href="api/index.html">Browse $($types.Count) documented types and $($members.Count) XML members</a>.</p></section>
<section><h2>Build information</h2><p>Version $Version · generated $([DateTime]::UtcNow.ToString("u"))</p></section>
"@
    Set-Content -LiteralPath (Join-Path $Destination "index.html") -Value (Get-PublisherStudioHtmlPage -Title "PublisherStudio $Version documentation" -Body $indexBody) -Encoding utf8
    Copy-Item -LiteralPath $XmlPath -Destination (Join-Path $Destination "PublisherStudio.Web.xml") -Force
}

function Get-PublisherStudioRelativePath {
    param(
        [Parameter(Mandatory)][string]$Root,
        [Parameter(Mandatory)][string]$Path
    )

    $rootFull = [IO.Path]::GetFullPath($Root).TrimEnd([char[]]@('\', '/'))
    $pathFull = [IO.Path]::GetFullPath($Path)
    $prefix = $rootFull + [IO.Path]::DirectorySeparatorChar
    if ($pathFull.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        return $pathFull.Substring($prefix.Length)
    }
    return $pathFull
}


function Assert-PublisherStudioGeneratedHtmlPreflight {
    param([Parameter(Mandatory)][string]$SiteRoot)

    $validator = Join-Path $RepositoryRoot 'build/Assert-PagesArtifact.ps1'
    if (-not (Test-Path -LiteralPath $validator -PathType Leaf)) { throw "PowerShell documentation HTML preflight is missing: $validator" }

    Write-Host "Validating generated DocFX HTML accessibility and local links before the long PDF render..." -ForegroundColor DarkCyan
    # The PowerShell validator throws on failure and does not set a native exit code.
    & $validator -Source $SiteRoot -HtmlOnly
    $browser = Find-PublisherStudioDocumentationBrowser
    if ($null -eq $browser) {
        throw 'The Mermaid layout gate needs Chrome, Edge, or Chromium. Install a supported browser or set the documentation browser path.'
    }
    $script:printMermaidDiagrams = & (Join-Path $RepositoryRoot 'build/Assert-MermaidLayout.ps1') -SiteRoot $SiteRoot -BrowserPath $browser.Path -ScratchRoot $documentationToolCacheRoot -CollectPrintDiagrams
    Write-Host "Generated DocFX HTML preflight passed before PDF rendering." -ForegroundColor DarkGreen
}

function New-PublisherStudioDocfxPdfLinkStub {
    param([Parameter(Mandatory)][string]$Path)

    $stub = @"
%PDF-1.4
% PublisherStudio build-time DocFX link-validation placeholder
1 0 obj
<< /Type /Catalog >>
endobj
trailer
<< /Root 1 0 R >>
%%EOF
"@
    [IO.File]::WriteAllText($Path, $stub, [Text.Encoding]::ASCII)
}

function Test-PublisherStudioDocfxPdfLinkStub {
    param([Parameter(Mandatory)][string]$Path)

    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $false }
    try {
        $stream = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
        try {
            $bufferLength = [Math]::Min(512, [int]$stream.Length)
            $buffer = New-Object byte[] $bufferLength
            $read = $stream.Read($buffer, 0, $buffer.Length)
            if ($read -le 0) { return $false }
            $prefixText = [Text.Encoding]::ASCII.GetString($buffer, 0, $read)
            return $prefixText.IndexOf('PublisherStudio build-time DocFX link-validation placeholder', [StringComparison]::Ordinal) -ge 0
        }
        finally { $stream.Dispose() }
    }
    catch {
        return $false
    }
}

function Install-PublisherStudioWebsiteThemeAssets {
    param([Parameter(Mandatory)][string]$SiteRoot)

    $themeSourceRoot = Join-Path $docsRoot "templates\publisherstudio\public"
    $cssSource = Join-Path $themeSourceRoot "main.css"
    $javascriptSource = Join-Path $themeSourceRoot "main.js"
    $mermaidSource = Join-Path $themeSourceRoot "mermaid-layout.js"
    $faviconSource = Join-Path $themeSourceRoot "favicon.ico"
    $faviconSvgSource = Join-Path $themeSourceRoot "favicon.svg"
    $logoSource = Join-Path $themeSourceRoot "logo.svg"
    foreach ($requiredThemeSource in @($cssSource, $javascriptSource, $mermaidSource, $faviconSource, $faviconSvgSource, $logoSource)) {
        if (-not (Test-Path -LiteralPath $requiredThemeSource -PathType Leaf)) {
            throw "The PublisherStudio DocFX website theme source is incomplete: $requiredThemeSource"
        }
    }

    $assetRoot = Join-Path $SiteRoot "styles"
    New-Item -ItemType Directory -Path $assetRoot -Force | Out-Null
    $cssTarget = Join-Path $assetRoot "publisherstudio-kawaii.css"
    $javascriptTarget = Join-Path $assetRoot "publisherstudio-kawaii.js"
    Copy-Item -LiteralPath $cssSource -Destination $cssTarget -Force
    Copy-Item -LiteralPath $javascriptSource -Destination $javascriptTarget -Force
    $mermaidTarget = Join-Path $assetRoot 'mermaid-layout.js'
    Copy-Item -LiteralPath $mermaidSource -Destination $mermaidTarget -Force
    $mermaidHash = (Get-FileHash -LiteralPath $mermaidTarget -Algorithm SHA256).Hash.Substring(0, 12).ToLowerInvariant()
    Copy-Item -LiteralPath $faviconSource -Destination (Join-Path $SiteRoot "favicon.ico") -Force
    Copy-Item -LiteralPath $faviconSvgSource -Destination (Join-Path $SiteRoot "favicon.svg") -Force
    Copy-Item -LiteralPath $logoSource -Destination (Join-Path $SiteRoot "logo.svg") -Force

    $cssHash = (Get-FileHash -LiteralPath $cssTarget -Algorithm SHA256).Hash.Substring(0, 12).ToLowerInvariant()
    $javascriptHash = (Get-FileHash -LiteralPath $javascriptTarget -Algorithm SHA256).Hash.Substring(0, 12).ToLowerInvariant()
    $faviconSvgHash = (Get-FileHash -LiteralPath (Join-Path $SiteRoot "favicon.svg") -Algorithm SHA256).Hash.Substring(0, 12).ToLowerInvariant()
    $faviconIcoHash = (Get-FileHash -LiteralPath (Join-Path $SiteRoot "favicon.ico") -Algorithm SHA256).Hash.Substring(0, 12).ToLowerInvariant()
    $themeBootstrap = @'
<script data-publisherstudio-theme-bootstrap="true">
(function () {
  var cookieName = "publisherstudio-docs-theme";
  var valid = { light: true, dark: true, auto: true };
  var preference = null;
  var prefix = encodeURIComponent(cookieName) + "=";
  try {
    document.cookie.split(";").some(function (part) {
      part = part.trim();
      if (part.indexOf(prefix) === 0) {
        try { preference = decodeURIComponent(part.substring(prefix.length)); }
        catch (_) { preference = null; }
        return true;
      }
      return false;
    });
    if (!valid[preference]) preference = localStorage.getItem(cookieName);
    if (!valid[preference]) preference = localStorage.getItem("theme");
  } catch (_) { }
  if (!valid[preference]) preference = "auto";
  var resolved = preference === "auto"
    ? (window.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light")
    : preference;
  document.documentElement.dataset.publisherstudioThemePreference = preference;
  document.documentElement.setAttribute("data-bs-theme", resolved);
  try {
    localStorage.setItem(cookieName, preference);
    localStorage.setItem("theme", preference);
  } catch (_) { }
  var secure = location.protocol === "https:" ? "; Secure" : "";
  document.cookie = prefix + encodeURIComponent(preference) + "; Max-Age=31536000; Path=/; SameSite=Lax" + secure;
})();
</script>
'@

    $siteRootFull = [IO.Path]::GetFullPath($SiteRoot)
    # Resolve the bundled DocFX Mermaid ES module from the generated files, not a
    # version-specific chunk hash. Its own relative dependency imports stay intact.
    $publicRoot = Join-Path $siteRootFull "public"
    $mermaidModules = @()
    if (Test-Path -LiteralPath $publicRoot -PathType Container) {
        $mermaidModules = @(Get-ChildItem -LiteralPath $publicRoot -File -Recurse | Where-Object {
            $_.Name -match '^mermaid\.core(?:-[A-Za-z0-9_-]+)?(?:\.min)?\.js$'
        })
        if ($mermaidModules.Count -eq 0) {
            $mermaidModules = @(Get-ChildItem -LiteralPath $publicRoot -File -Recurse | Where-Object {
                $_.Name -match '^mermaid\.esm(?:-[A-Za-z0-9_-]+)?(?:\.min)?\.js$'
            })
        }
    }
    if ($mermaidModules.Count -gt 1) {
        throw "Ambiguous generated DocFX Mermaid modules under $publicRoot. Remove stale generated output and rebuild documentation."
    }
    $mermaidAttribute = ''
    if ($mermaidModules.Count -eq 1) {
        $mermaidRelative = (Get-PublisherStudioRelativePath -Root $siteRootFull -Path $mermaidModules[0].FullName).Replace('\', '/')
        $mermaidAttribute = ' data-docs-mermaid="../' + [System.Net.WebUtility]::HtmlEncode($mermaidRelative) + '"'
    }
    else {
        Write-Warning "No standalone Mermaid ES module was generated by DocFX under $publicRoot."
    }
    $updatedCount = 0
    foreach ($file in @(Get-ChildItem -LiteralPath $siteRootFull -Filter "*.html" -File -Recurse -ErrorAction SilentlyContinue)) {
        if ($file.FullName -like "*\.print-book\*") { continue }
        $relative = (Get-PublisherStudioRelativePath -Root $siteRootFull -Path $file.FullName).Replace('\', '/')
        $depth = [Math]::Max(0, @($relative.Split('/') | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }).Count - 1)
        $prefixPath = if ($depth -gt 0) { ("../" * $depth) -join "" } else { "" }
        $cssHref = $prefixPath + "styles/publisherstudio-kawaii.css?v=$cssHash"
        $javascriptHref = $prefixPath + "styles/publisherstudio-kawaii.js?v=$javascriptHash"
        # Version favicon URLs because browsers cache site icons more aggressively than normal assets.
        $faviconSvgHref = $prefixPath + "favicon.svg?v=$faviconSvgHash"
        $faviconIcoHref = $prefixPath + "favicon.ico?v=$faviconIcoHash"
        $html = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8
        $updated = $html
        # Own Mermaid source before DocFX's browser script can replace it with an SVG.
        $updated = [regex]::Replace($updated, '(?is)<pre>\s*<code class="(?:lang|language)-mermaid">(?<source>.*?)</code>\s*</pre>', {
            param($match)
            '<div class="publisherstudio-mermaid-diagram" data-docs-mermaid-source>' + $match.Groups['source'].Value + '</div>'
        })
        # Keep the generated document envelope canonical. Some repaired PublisherStudio pages
        # inherited a duplicated DOCTYPE while LocalGPT emits exactly one.
        $updated = [regex]::Replace($updated, '(?is)^\s*(?:<!DOCTYPE\s+html>\s*){2,}', "<!DOCTYPE html>`r`n")

        if ($updated -notmatch '(?i)<html\b[^>]*\bpublisherstudio-kawaii-docs\b') {
            if ($updated -match '(?i)<html\b[^>]*\bclass\s*=\s*"') {
                $updated = [regex]::Replace($updated, '(?i)(<html\b[^>]*\bclass\s*=\s*")', '${1}publisherstudio-kawaii-docs ', 1)
            }
            elseif ($updated -match "(?i)<html\b[^>]*\bclass\s*=\s*'") {
                $updated = [regex]::Replace($updated, "(?i)(<html\b[^>]*\bclass\s*=\s*')", '${1}publisherstudio-kawaii-docs ', 1)
            }
            else {
                $updated = [regex]::Replace($updated, '(?i)<html\b', '<html class="publisherstudio-kawaii-docs"', 1)
            }
        }

        if ($updated -notmatch '(?i)data-publisherstudio-theme-bootstrap') {
            if ($updated -match '(?i)</head>') {
                $updated = [regex]::Replace($updated, '(?i)</head>', $themeBootstrap + "`r`n</head>", 1)
            }
        }

        $iconTags = '<link rel="icon" type="image/svg+xml" href="' + $faviconSvgHref + '" data-publisherstudio-favicon="true" />' + "`r`n" +
            '<link rel="alternate icon" href="' + $faviconIcoHref + '" />'
        if ($updated -match '(?i)<link\s+rel=["'']icon["''][^>]*>') {
            $updated = [regex]::Replace($updated, '(?i)<link\s+rel=["'']icon["''][^>]*>', $iconTags, 1)
        }
        elseif ($updated -notmatch '(?i)data-publisherstudio-favicon' -and $updated -match '(?i)</head>') {
            $updated = [regex]::Replace($updated, '(?i)</head>', $iconTags + "`r`n</head>", 1)
        }

        if ($updated -notmatch '(?i)data-publisherstudio-kawaii-style') {
            $styleTag = '<link rel="stylesheet" href="' + $cssHref + '" data-publisherstudio-kawaii-style="true" />'
            if ($updated -match '(?i)</head>') {
                $updated = [regex]::Replace($updated, '(?i)</head>', $styleTag + "`r`n</head>", 1)
            }
        }
        $scriptTag = '<script type="module" src="' + $javascriptHref + '" data-publisherstudio-kawaii-script="true"></script>'
        if ($updated.Contains('data-docs-mermaid-source')) {
            if (-not $mermaidAttribute) { throw "The generated PublisherStudio diagram in $relative has no bundled Mermaid module." }
            $scriptTag += '<script type="module" src="' + $prefixPath + 'styles/mermaid-layout.js?v=' + $mermaidHash + '"' + $mermaidAttribute + '></script>'
        }
        $existingThemeScript = '(?is)<script\b[^>]*\bdata-publisherstudio-kawaii-script\s*=[^>]*>\s*</script>'
        $updated = [regex]::Replace($updated, '(?is)<script\b[^>]*\bdata-docs-mermaid\s*=[^>]*>\s*</script>', '')
        if ($updated -match $existingThemeScript) {
            $updated = [regex]::Replace($updated, $existingThemeScript, $scriptTag)
        }
        elseif ($updated -match '(?i)</body>') {
            $updated = [regex]::Replace($updated, '(?i)</body>', $scriptTag + "`r`n</body>", 1)
        }

        if (-not [string]::Equals($updated, $html, [StringComparison]::Ordinal)) {
            [IO.File]::WriteAllText($file.FullName, $updated, [Text.UTF8Encoding]::new($false))
            $updatedCount++
        }
    }

    return $updatedCount
}

function Repair-PublisherStudioGeneratedHtmlLanguage {
    param([Parameter(Mandatory)][string]$SiteRoot)

    $siteRootFull = [IO.Path]::GetFullPath($SiteRoot)
    $updatedCount = 0
    foreach ($file in @(Get-ChildItem -LiteralPath $siteRootFull -Filter "*.html" -File -Recurse -ErrorAction SilentlyContinue)) {
        if ($file.FullName -like "*\.print-book\*") { continue }

        $html = [IO.File]::ReadAllText($file.FullName)
        $openingTagMatch = [regex]::Match($html, '(?i)<html\b[^>]*>')
        if (-not $openingTagMatch.Success) { continue }

        $openingTag = $openingTagMatch.Value
        if ($openingTag -match '(?i)\blang\s*=') { continue }

        $replacementTag = $openingTag.Insert(5, ' lang="en"')
        $updated = $html.Substring(0, $openingTagMatch.Index) +
            $replacementTag +
            $html.Substring($openingTagMatch.Index + $openingTagMatch.Length)
        [IO.File]::WriteAllText($file.FullName, $updated, [Text.UTF8Encoding]::new($false))
        $updatedCount++
    }

    return $updatedCount
}

function Test-PublisherStudioCompletePdf {
    param(
        [Parameter(Mandatory)][string]$Path,
        [long]$MinimumBytes = 65536
    )

    $file = Get-Item -LiteralPath $Path -ErrorAction SilentlyContinue
    if ($null -eq $file -or $file.Length -lt $MinimumBytes) { return $false }

    $stream = [IO.File]::OpenRead($file.FullName)
    try {
        $buffer = New-Object byte[] 16384
        $read = $stream.Read($buffer, 0, $buffer.Length)
        if ($read -le 0) { return $false }
        $prefix = [Text.Encoding]::ASCII.GetString($buffer, 0, $read)
        if (-not $prefix.StartsWith("%PDF-", [StringComparison]::Ordinal) -or $prefix -match 'Deterministic fallback documentation index') { return $false }

        # Durable chunk reuse must reject browser output that was interrupted after writing a
        # plausible PDF header. A complete PDF keeps an %%EOF marker close to the physical end.
        $tailLength = [int][Math]::Min(65536L, [long]$file.Length)
        [void]$stream.Seek(-$tailLength, [IO.SeekOrigin]::End)
        $tailBuffer = New-Object byte[] $tailLength
        $tailRead = $stream.Read($tailBuffer, 0, $tailBuffer.Length)
        if ($tailRead -le 0) { return $false }
        $tail = [Text.Encoding]::ASCII.GetString($tailBuffer, 0, $tailRead)
        return $tail.IndexOf('%%EOF', [StringComparison]::Ordinal) -ge 0
    }
    finally {
        $stream.Dispose()
    }
}

function Find-PublisherStudioDocumentationBrowser {
    param([string]$ExcludePath = '')

    $candidates = [System.Collections.Generic.List[object]]::new()
    if (-not [string]::IsNullOrWhiteSpace($env:PUBLISHERSTUDIO_DOCUMENTATION_BROWSER)) {
        $candidates.Add([pscustomobject]@{ Path = $env:PUBLISHERSTUDIO_DOCUMENTATION_BROWSER; Name = "configured-browser" })
    }

    $programFilesX86 = [Environment]::GetEnvironmentVariable("ProgramFiles(x86)")
    if (-not [string]::IsNullOrWhiteSpace($env:ProgramFiles)) {
        $candidates.Add([pscustomobject]@{ Path = (Join-Path $env:ProgramFiles "Microsoft\Edge\Application\msedge.exe"); Name = "Microsoft Edge" })
        $candidates.Add([pscustomobject]@{ Path = (Join-Path $env:ProgramFiles "Google\Chrome\Application\chrome.exe"); Name = "Google Chrome" })
    }
    if (-not [string]::IsNullOrWhiteSpace($programFilesX86)) {
        $candidates.Add([pscustomobject]@{ Path = (Join-Path $programFilesX86 "Microsoft\Edge\Application\msedge.exe"); Name = "Microsoft Edge" })
        $candidates.Add([pscustomobject]@{ Path = (Join-Path $programFilesX86 "Google\Chrome\Application\chrome.exe"); Name = "Google Chrome" })
    }
    if (-not [string]::IsNullOrWhiteSpace($localApplicationData)) {
        $candidates.Add([pscustomobject]@{ Path = (Join-Path $localApplicationData "Microsoft\Edge\Application\msedge.exe"); Name = "Microsoft Edge" })
        $candidates.Add([pscustomobject]@{ Path = (Join-Path $localApplicationData "Google\Chrome\Application\chrome.exe"); Name = "Google Chrome" })
    }

    # macOS GUI applications are not normally placed on PATH. Probe the standard application
    # bundles so the preferred single-browser PDF path is available there just as it is on Windows.
    if ([IO.Path]::DirectorySeparatorChar -ne '\') {
        $unixName = ''
        try { $unixName = [string](& uname -s 2>$null | Select-Object -First 1) } catch { $unixName = '' }
        if ([string]::Equals($unixName.Trim(), 'Darwin', [StringComparison]::OrdinalIgnoreCase)) {
            $homePath = [Environment]::GetFolderPath([Environment+SpecialFolder]::UserProfile)
            $applicationRoots = [System.Collections.Generic.List[string]]::new()
            $applicationRoots.Add('/Applications')
            if (-not [string]::IsNullOrWhiteSpace($homePath)) { $applicationRoots.Add((Join-Path $homePath 'Applications')) }
            foreach ($applicationRoot in $applicationRoots) {
                $candidates.Add([pscustomobject]@{ Path = (Join-Path $applicationRoot 'Google Chrome.app/Contents/MacOS/Google Chrome'); Name = 'Google Chrome' })
                $candidates.Add([pscustomobject]@{ Path = (Join-Path $applicationRoot 'Microsoft Edge.app/Contents/MacOS/Microsoft Edge'); Name = 'Microsoft Edge' })
                $candidates.Add([pscustomobject]@{ Path = (Join-Path $applicationRoot 'Chromium.app/Contents/MacOS/Chromium'); Name = 'Chromium' })
            }
        }
    }

    foreach ($commandName in @("msedge", "microsoft-edge", "microsoft-edge-stable", "chrome", "google-chrome", "google-chrome-stable", "chromium", "chromium-browser")) {
        $command = Get-Command $commandName -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($null -ne $command) {
            $commandPath = if (-not [string]::IsNullOrWhiteSpace([string]$command.Source)) { [string]$command.Source } else { [string]$command.Path }
            if (-not [string]::IsNullOrWhiteSpace($commandPath)) {
                $candidates.Add([pscustomobject]@{ Path = $commandPath; Name = $commandName })
            }
        }
    }

    $visited = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($candidate in $candidates) {
        if ([string]::IsNullOrWhiteSpace([string]$candidate.Path)) { continue }
        try { $fullPath = [IO.Path]::GetFullPath([string]$candidate.Path) }
        catch { continue }
        if (-not $visited.Add($fullPath)) { continue }
        if (-not [string]::IsNullOrWhiteSpace($ExcludePath) -and [string]::Equals($fullPath, $ExcludePath, [StringComparison]::OrdinalIgnoreCase)) { continue }
        if (Test-Path -LiteralPath $fullPath -PathType Leaf) {
            return [pscustomobject]@{ Path = $fullPath; Name = [string]$candidate.Name }
        }
    }

    return $null
}

function Get-PublisherStudioPrintPageFiles {
    param([Parameter(Mandatory)][string]$SiteRoot)

    $siteRootFull = [IO.Path]::GetFullPath($SiteRoot)
    $allFiles = @(
        Get-ChildItem -LiteralPath $siteRootFull -Filter "*.html" -File -Recurse -ErrorAction SilentlyContinue |
            Where-Object {
                $_.Name -notin @("toc.html", "404.html", "search.html") -and
                $_.FullName -notlike "*\.print-book\*"
            }
    )
    $byRelativePath = New-Object 'System.Collections.Generic.Dictionary[string,object]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($file in $allFiles) {
        $relative = (Get-PublisherStudioRelativePath -Root $siteRootFull -Path $file.FullName).Replace('\', '/')
        $byRelativePath[$relative] = $file
    }

    $ordered = [System.Collections.Generic.List[object]]::new()
    $seen = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $addRelativePath = {
        param([string]$RelativePath)
        if ([string]::IsNullOrWhiteSpace($RelativePath)) { return }
        $normalized = $RelativePath.Replace('\', '/').TrimStart([char]'/')
        if ($byRelativePath.ContainsKey($normalized) -and $seen.Add($normalized)) {
            $ordered.Add($byRelativePath[$normalized])
        }
    }

    & $addRelativePath "index.html"
    foreach ($tocRelativePath in @("guide/toc.html", "api/toc.html")) {
        $tocPath = Join-Path $siteRootFull ($tocRelativePath.Replace('/', [IO.Path]::DirectorySeparatorChar))
        if (-not (Test-Path -LiteralPath $tocPath -PathType Leaf)) { continue }
        $tocDirectory = Split-Path -Parent $tocPath
        $tocHtml = Get-Content -LiteralPath $tocPath -Raw -Encoding UTF8
        foreach ($match in [regex]::Matches($tocHtml, '(?i)href\s*=\s*["''](?<value>[^"'']+\.html(?:[?#][^"'']*)?)["'']')) {
            $href = [Net.WebUtility]::HtmlDecode($match.Groups['value'].Value)
            $href = $href.Split('#')[0].Split('?')[0]
            if ([string]::IsNullOrWhiteSpace($href) -or [Uri]::IsWellFormedUriString($href, [UriKind]::Absolute)) { continue }
            try {
                $decodedHref = [Uri]::UnescapeDataString($href)
                $resolved = [IO.Path]::GetFullPath((Join-Path $tocDirectory ($decodedHref.Replace('/', [IO.Path]::DirectorySeparatorChar))))
                $relative = (Get-PublisherStudioRelativePath -Root $siteRootFull -Path $resolved).Replace('\', '/')
                & $addRelativePath $relative
            }
            catch { }
        }
    }

    foreach ($file in @($allFiles | Sort-Object FullName)) {
        $relative = (Get-PublisherStudioRelativePath -Root $siteRootFull -Path $file.FullName).Replace('\', '/')
        & $addRelativePath $relative
    }
    return @($ordered)
}

function Get-PublisherStudioHtmlDocumentTitle {
    param(
        [Parameter(Mandatory)][string]$Html,
        [Parameter(Mandatory)][string]$Fallback
    )

    foreach ($pattern in @('(?is)<h1\b[^>]*>(?<value>.*?)</h1>', '(?is)<title\b[^>]*>(?<value>.*?)</title>')) {
        $match = [regex]::Match($Html, $pattern)
        if ($match.Success) {
            $withoutTags = [regex]::Replace($match.Groups['value'].Value, '<[^>]+>', ' ')
            $decoded = [Net.WebUtility]::HtmlDecode($withoutTags)
            $normalized = [regex]::Replace($decoded, '\s+', ' ').Trim()
            if (-not [string]::IsNullOrWhiteSpace($normalized)) { return $normalized }
        }
    }
    return $Fallback
}

function Get-PublisherStudioHtmlDocumentBody {
    param([Parameter(Mandatory)][string]$Html)

    $withoutScripts = [regex]::Replace($Html, '(?is)<script\b[^>]*>.*?</script>', '')
    foreach ($pattern in @('(?is)<article\b[^>]*>(?<value>.*?)</article>', '(?is)<main\b[^>]*>(?<value>.*?)</main>', '(?is)<body\b[^>]*>(?<value>.*?)</body>')) {
        $match = [regex]::Match($withoutScripts, $pattern)
        if ($match.Success) { return $match.Groups['value'].Value }
    }
    return $withoutScripts
}


function Get-PublisherStudioApiMemberSectionPresentation {
    param([Parameter(Mandatory)][string]$Name)

    switch ($Name) {
        "Constructors" { return [pscustomobject]@{ Key = "constructors"; IconHtml = "&#x2728;"; Accent = "#a855f7" } }
        "Fields" { return [pscustomobject]@{ Key = "fields"; IconHtml = "&#x1F9F6;"; Accent = "#f59e0b" } }
        "Properties" { return [pscustomobject]@{ Key = "properties"; IconHtml = "&#x1F43E;"; Accent = "#06b6d4" } }
        "Methods" { return [pscustomobject]@{ Key = "methods"; IconHtml = "&#x2699;&#xFE0F;"; Accent = "#3b82f6" } }
        "Events" { return [pscustomobject]@{ Key = "events"; IconHtml = "&#x26A1;"; Accent = "#ec4899" } }
        "Operators" { return [pscustomobject]@{ Key = "operators"; IconHtml = "&#x2797;"; Accent = "#f97316" } }
        "Explicit Interface Implementations" { return [pscustomobject]@{ Key = "explicit-interface-implementations"; IconHtml = "&#x1F517;"; Accent = "#14b8a6" } }
        "Extension Methods" { return [pscustomobject]@{ Key = "extension-methods"; IconHtml = "&#x1F9E9;"; Accent = "#22c55e" } }
    }
    return $null
}

function Get-PublisherStudioApiKindPresentation {
    param([AllowEmptyString()][string]$Kind)

    switch ($Kind) {
        "Interface" { return [pscustomobject]@{ Key = "interfaces"; Label = "Interfaces"; IconHtml = "&#x1F43E;"; Accent = "#8b5cf6"; Order = 10 } }
        "Class" { return [pscustomobject]@{ Key = "classes"; Label = "Classes"; IconHtml = "&#x2728;"; Accent = "#ec4899"; Order = 20 } }
        "Struct" { return [pscustomobject]@{ Key = "structs"; Label = "Structs"; IconHtml = "&#x1F9E9;"; Accent = "#06b6d4"; Order = 30 } }
        "Record" { return [pscustomobject]@{ Key = "records"; Label = "Records"; IconHtml = "&#x1F4DA;"; Accent = "#6366f1"; Order = 40 } }
        "Enum" { return [pscustomobject]@{ Key = "enums"; Label = "Enums"; IconHtml = "&#x1F3A8;"; Accent = "#f59e0b"; Order = 50 } }
        "Delegate" { return [pscustomobject]@{ Key = "delegates"; Label = "Delegates"; IconHtml = "&#x1F380;"; Accent = "#f472b6"; Order = 60 } }
        default { return [pscustomobject]@{ Key = "other-types"; Label = "Other types"; IconHtml = "&#x1F338;"; Accent = "#64748b"; Order = 90 } }
    }
}

function Get-PublisherStudioApiMemberSectionName {
    param([Parameter(Mandatory)][string]$HeadingHtml)

    $withoutDecorations = [regex]::Replace(
        $HeadingHtml,
        '(?is)<span\b[^>]*\bclass=["''][^"'']*\bpublisherstudio-api-member-(?:icon|count)\b[^"'']*["''][^>]*>.*?</span>',
        '')
    $withoutTags = [regex]::Replace($withoutDecorations, '<[^>]+>', ' ')
    return [regex]::Replace([Net.WebUtility]::HtmlDecode($withoutTags), '\s+', ' ').Trim()
}

function Get-PublisherStudioApiMemberEntryCount {
    param([Parameter(Mandatory)][string]$SectionHtml)

    $headingCount = [regex]::Matches($SectionHtml, '(?is)<h3\b').Count
    if ($headingCount -gt 0) { return $headingCount }

    $tableBodyMatches = [regex]::Matches($SectionHtml, '(?is)<tbody\b[^>]*>(?<body>.*?)</tbody>')
    $rowCount = 0
    foreach ($tableBodyMatch in $tableBodyMatches) {
        $rowCount += [regex]::Matches($tableBodyMatch.Groups['body'].Value, '(?is)<tr\b').Count
    }
    if ($rowCount -gt 0) { return $rowCount }
    return 1
}

function Get-PublisherStudioApiMemberSections {
    param([Parameter(Mandatory)][string]$Html)

    $sections = [System.Collections.Generic.List[object]]::new()
    $seen = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $headings = @([regex]::Matches($Html, '(?is)<h2\b[^>]*\bid=["''](?<id>[^"'']+)["''][^>]*>(?<value>.*?)</h2>'))
    for ($index = 0; $index -lt $headings.Count; $index++) {
        $match = $headings[$index]
        $name = Get-PublisherStudioApiMemberSectionName -HeadingHtml $match.Groups['value'].Value
        $presentation = Get-PublisherStudioApiMemberSectionPresentation -Name $name
        if ($null -eq $presentation) { continue }

        $id = [Net.WebUtility]::HtmlDecode($match.Groups['id'].Value).Trim()
        if ([string]::IsNullOrWhiteSpace($id) -or -not $seen.Add($id)) { continue }
        $contentStart = $match.Index + $match.Length
        $contentEnd = if ($index + 1 -lt $headings.Count) { $headings[$index + 1].Index } else { $Html.Length }
        $sectionHtml = if ($contentEnd -gt $contentStart) { $Html.Substring($contentStart, $contentEnd - $contentStart) } else { '' }
        $count = Get-PublisherStudioApiMemberEntryCount -SectionHtml $sectionHtml
        $sections.Add([pscustomobject]@{
            Name = $name
            Id = $id
            Key = [string]$presentation.Key
            IconHtml = [string]$presentation.IconHtml
            Accent = [string]$presentation.Accent
            Count = $count
        })
    }
    return @($sections)
}

function Convert-PublisherStudioApiMemberItems {
    param([Parameter(Mandatory)][string]$Html)

    if ($Html -match '(?i)publisherstudio-api-member-item') { return $Html }
    $itemEvaluator = [Text.RegularExpressions.MatchEvaluator]{
        param($match)
        return '<section class="publisherstudio-api-member-item">' + $match.Groups['heading'].Value + '<div class="publisherstudio-api-member-item-body">' + $match.Groups['content'].Value + '</div></section>'
    }
    return [regex]::Replace(
        $Html,
        '(?is)(?<heading><h3\b[^>]*>.*?</h3>)(?<content>.*?)(?=<h3\b|$)',
        $itemEvaluator)
}

function Convert-PublisherStudioApiMemberPanels {
    param([Parameter(Mandatory)][string]$Html)

    if ($Html -match '(?i)publisherstudio-api-member-panel') {
        return [pscustomobject]@{ Html = $Html; PanelCount = 0 }
    }

    $script:publisherStudioApiPanelCounter = 0
    $panelEvaluator = [Text.RegularExpressions.MatchEvaluator]{
        param($match)
        $name = Get-PublisherStudioApiMemberSectionName -HeadingHtml $match.Groups['headingBody'].Value
        $presentation = Get-PublisherStudioApiMemberSectionPresentation -Name $name
        if ($null -eq $presentation) { return $match.Value }

        $attrs = $match.Groups['attrs'].Value
        $idMatch = [regex]::Match($attrs, '(?i)\bid=["''](?<id>[^"'']+)["'']')
        $id = if ($idMatch.Success) { [Net.WebUtility]::HtmlDecode($idMatch.Groups['id'].Value).Trim() } else { [string]$presentation.Key }
        $content = Convert-PublisherStudioApiMemberItems -Html $match.Groups['content'].Value
        $count = Get-PublisherStudioApiMemberEntryCount -SectionHtml $content
        $countLabel = if ($count -eq 1) { '1 item' } else { "$count items" }
        $script:publisherStudioApiPanelCounter++

        return '<section class="publisherstudio-api-member-panel publisherstudio-api-member-panel--' + [string]$presentation.Key + '" data-member-kind="' + (ConvertTo-PublisherStudioHtml $name) + '" style="--publisherstudio-api-accent:' + [string]$presentation.Accent + ';" role="region" aria-labelledby="' + (ConvertTo-PublisherStudioHtml $id) + '">' +
            '<h2' + $attrs + '><span class="publisherstudio-api-member-icon" aria-hidden="true">' + [string]$presentation.IconHtml + '</span>' + $match.Groups['headingBody'].Value + '<span class="publisherstudio-api-member-count" aria-label="' + $countLabel + '">' + $count + '</span></h2>' +
            '<div class="publisherstudio-api-member-panel-body">' + $content + '</div></section>'
    }

    $updated = [regex]::Replace(
        $Html,
        '(?is)<h2\b(?<attrs>[^>]*)>(?<headingBody>.*?)</h2>(?<content>.*?)(?=<h2\b|</article>)',
        $panelEvaluator)
    $panelCount = [int]$script:publisherStudioApiPanelCounter
    Remove-Variable -Name publisherStudioApiPanelCounter -Scope Script -ErrorAction SilentlyContinue
    return [pscustomobject]@{ Html = $updated; PanelCount = $panelCount }
}

function Convert-PublisherStudioApiKawaiiDetails {
    param([Parameter(Mandatory)][string]$Html)

    $updated = [regex]::Replace($Html, '(?i)>\s*Property Value\s*<', '>Value<')
    $updated = [regex]::Replace($updated, '(?i)>\s*Field Value\s*<', '>Value<')
    if ($updated -match '(?i)publisherstudio-api-neko-note') { return $updated }

    $headingMatch = [regex]::Match($updated, '(?is)<h1\b[^>]*>(?<value>.*?)</h1>')
    if (-not $headingMatch.Success) { return $updated }
    $headingText = [regex]::Replace([Net.WebUtility]::HtmlDecode([regex]::Replace($headingMatch.Groups['value'].Value, '<[^>]+>', ' ')), '\s+', ' ').Trim()
    $isNamespace = $headingText.StartsWith('Namespace ', [StringComparison]::OrdinalIgnoreCase)
    $label = if ($isNamespace) { 'Neko & Puppy namespace shelf' } else { 'Neko & Puppy type guide' }
    $message = if ($isNamespace) {
        'Types are grouped by kind, so every interface, class, and helper lands in a cozy little home, nya~ woof!' 
    }
    else {
        'Tiny paws, tidy details: constructors, properties, methods, and events stay cuddled up with the type that owns them, nya~ woof!' 
    }
    $note = '<aside class="publisherstudio-api-neko-note" role="note"><span class="publisherstudio-api-neko-mascot" aria-hidden="true">&#x1F431;&#x2009;&#x1F436;</span><span><strong>' + $label + '</strong> · ' + $message + '</span></aside>'
    return $updated.Insert($headingMatch.Index + $headingMatch.Length, $note)
}

function Update-PublisherStudioApiPresentation {
    param([Parameter(Mandatory)][string]$SiteRoot)

    $apiSiteRoot = Join-Path $SiteRoot "api"
    if (-not (Test-Path -LiteralPath $apiSiteRoot -PathType Container)) { return 0 }
    $panelCount = 0
    foreach ($file in @(Get-ChildItem -LiteralPath $apiSiteRoot -Filter "*.html" -File -Recurse -ErrorAction SilentlyContinue)) {
        if ($file.Name -in @("toc.html", "index.html", "404.html", "search.html")) { continue }
        $html = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8
        $result = Convert-PublisherStudioApiMemberPanels -Html $html
        $updatedHtml = Convert-PublisherStudioApiKawaiiDetails -Html ([string]$result.Html)
        if ([string]::Equals($updatedHtml, $html, [StringComparison]::Ordinal)) { continue }
        [IO.File]::WriteAllText($file.FullName, $updatedHtml, [Text.UTF8Encoding]::new($false))
        $panelCount += [int]$result.PanelCount
    }
    return $panelCount
}

function Get-PublisherStudioApiPageMetadata {
    param(
        [Parameter(Mandatory)][string]$Title,
        [Parameter(Mandatory)][string]$Html
    )

    $kind = "API"
    $displayName = $Title
    foreach ($candidateKind in @("Namespace", "Class", "Interface", "Struct", "Enum", "Delegate", "Record")) {
        $prefix = $candidateKind + " "
        if ($Title.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
            $kind = $candidateKind
            $displayName = $Title.Substring($prefix.Length).Trim()
            break
        }
    }

    $namespaceName = ""
    if ($kind -eq "Namespace") {
        $namespaceName = $displayName
    }
    else {
        $text = [regex]::Replace($Html, '<[^>]+>', ' ')
        $text = [regex]::Replace([Net.WebUtility]::HtmlDecode($text), '\s+', ' ')
        $namespaceMatch = [regex]::Match($text, '(?i)\bNamespace:\s*(?<value>[A-Za-z_][A-Za-z0-9_.]*)')
        if ($namespaceMatch.Success) { $namespaceName = $namespaceMatch.Groups['value'].Value }
    }

    return [pscustomobject]@{
        Kind = $kind
        DisplayName = $displayName
        Namespace = $namespaceName
        MemberSections = @(Get-PublisherStudioApiMemberSections -Html $Html)
    }
}

function Convert-PublisherStudioPrintDocumentAnchors {
    param(
        [Parameter(Mandatory)][string]$Html,
        [Parameter(Mandatory)][string]$PageAnchor
    )

    $idEvaluator = [Text.RegularExpressions.MatchEvaluator]{
        param($match)
        $attribute = $match.Groups['attribute'].Value
        $quote = $match.Groups['quote'].Value
        $value = $match.Groups['value'].Value
        if ($value.StartsWith($PageAnchor + '-', [StringComparison]::OrdinalIgnoreCase)) { return $match.Value }
        return $attribute + '=' + $quote + $PageAnchor + '-' + $value + $quote
    }
    $result = [regex]::Replace($Html, '(?<attribute>id|name)\s*=\s*(?<quote>["''])(?<value>[^"'']+)(?:\k<quote>)', $idEvaluator, [Text.RegularExpressions.RegexOptions]::IgnoreCase)

    $hrefEvaluator = [Text.RegularExpressions.MatchEvaluator]{
        param($match)
        $quote = $match.Groups['quote'].Value
        $fragment = $match.Groups['fragment'].Value.TrimStart([char]'#')
        if ([string]::IsNullOrWhiteSpace($fragment)) { return $match.Value }
        return 'href=' + $quote + '#' + $PageAnchor + '-' + $fragment + $quote
    }
    return [regex]::Replace($result, 'href\s*=\s*(?<quote>["''])(?<fragment>#[^"'']+)(?:\k<quote>)', $hrefEvaluator, [Text.RegularExpressions.RegexOptions]::IgnoreCase)
}

function Update-PublisherStudioApiNavigation {
    param([Parameter(Mandatory)][string]$SiteRoot)

    $apiSiteRoot = Join-Path $SiteRoot "api"
    $tocHtmlPath = Join-Path $apiSiteRoot "toc.html"
    if (-not (Test-Path -LiteralPath $tocHtmlPath -PathType Leaf)) { return 0 }

    $pageMap = New-Object 'System.Collections.Generic.Dictionary[string,object]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($file in @(Get-ChildItem -LiteralPath $apiSiteRoot -Filter "*.html" -File -Recurse -ErrorAction SilentlyContinue)) {
        if ($file.Name -in @("toc.html", "index.html", "404.html", "search.html")) { continue }
        $html = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8
        $title = Get-PublisherStudioHtmlDocumentTitle -Html $html -Fallback $file.BaseName
        $body = Get-PublisherStudioHtmlDocumentBody -Html $html
        $metadata = Get-PublisherStudioApiPageMetadata -Title $title -Html $body
        $relative = (Get-PublisherStudioRelativePath -Root $apiSiteRoot -Path $file.FullName).Replace('\', '/')
        $pageMap[$relative] = [pscustomobject]@{
            Kind = [string]$metadata.Kind
            DisplayName = [string]$metadata.DisplayName
            Namespace = [string]$metadata.Namespace
            MemberSections = @($metadata.MemberSections)
        }
    }
    if ($pageMap.Count -eq 0) { return 0 }

    $tocHtml = Get-Content -LiteralPath $tocHtmlPath -Raw -Encoding UTF8
    $script:publisherStudioNavigationGroupCounter = 0
    $evaluator = [Text.RegularExpressions.MatchEvaluator]{
        param($match)
        $href = [Net.WebUtility]::HtmlDecode($match.Groups['href'].Value)
        $hrefPath = $href.Split('#')[0].Split('?')[0]
        if ([string]::IsNullOrWhiteSpace($hrefPath) -or [Uri]::IsWellFormedUriString($hrefPath, [UriKind]::Absolute)) { return $match.Value }
        try { $normalized = [Uri]::UnescapeDataString($hrefPath).Replace('\', '/').TrimStart([char]'/') }
        catch { return $match.Value }
        if (-not $pageMap.ContainsKey($normalized)) { return $match.Value }

        $metadata = $pageMap[$normalized]
        $kindPresentation = Get-PublisherStudioApiKindPresentation -Kind ([string]$metadata.Kind)
        $attributes = $match.Groups['attrs'].Value
        $anchorHtml = '<a' + $attributes + ' data-publisherstudio-api-kind="' + (ConvertTo-PublisherStudioHtml ([string]$metadata.Kind)) + '" data-publisherstudio-api-namespace="' + (ConvertTo-PublisherStudioHtml ([string]$metadata.Namespace)) + '">'
        if ([string]$metadata.Kind -eq 'Namespace') {
            $anchorHtml += '<span class="publisherstudio-api-type-icon" aria-hidden="true">&#x1F431;</span>' + (ConvertTo-PublisherStudioHtml ([string]$metadata.DisplayName))
        }
        else {
            $anchorHtml += '<span class="publisherstudio-api-type-icon" aria-hidden="true">' + [string]$kindPresentation.IconHtml + '</span>' + (ConvertTo-PublisherStudioHtml ([string]$metadata.DisplayName))
        }
        $anchorHtml += '</a>'

        if (@($metadata.MemberSections).Count -gt 0) {
            $links = [Text.StringBuilder]::new()
            [void]$links.Append('<ul class="nav publisherstudio-api-member-groups" aria-label="API member groups">')
            foreach ($section in @($metadata.MemberSections)) {
                [void]$links.Append('<li class="nav-item publisherstudio-api-member-nav-item publisherstudio-api-member-nav-item--')
                [void]$links.Append((ConvertTo-PublisherStudioHtml ([string]$section.Key)))
                [void]$links.Append('"><a class="nav-link" href="')
                [void]$links.Append((ConvertTo-PublisherStudioHtml ($hrefPath + '#' + [string]$section.Id)))
                [void]$links.Append('"><span class="publisherstudio-api-member-nav-icon" aria-hidden="true">')
                [void]$links.Append([string]$section.IconHtml)
                [void]$links.Append('</span><span class="publisherstudio-api-member-nav-label">')
                [void]$links.Append((ConvertTo-PublisherStudioHtml ([string]$section.Name)))
                [void]$links.Append('</span><span class="publisherstudio-api-member-nav-count" aria-label="item count">')
                [void]$links.Append([string]$section.Count)
                [void]$links.Append('</span></a></li>')
            }
            [void]$links.Append('</ul>')
            $anchorHtml += $links.ToString()
        }

        $script:publisherStudioNavigationGroupCounter++
        return $anchorHtml
    }

    $updated = [regex]::Replace(
        $tocHtml,
        '(?is)<a(?<attrs>\b[^>]*\bhref=["''](?<href>[^"'']+\.html(?:[?#][^"'']*)?)["''][^>]*)>.*?</a>(?:\s*<ul\b[^>]*\bpublisherstudio-api-member-groups\b[^>]*>.*?</ul>)?',
        $evaluator)
    $groupCount = [int]$script:publisherStudioNavigationGroupCounter
    Remove-Variable -Name publisherStudioNavigationGroupCounter -Scope Script -ErrorAction SilentlyContinue

    if ($groupCount -gt 0 -and $updated -notmatch 'publisherstudio-group-api-navigation') {
        $navigationScript = @'
<script id="publisherstudio-group-api-navigation">
(() => {
  const order = ["Interface", "Class", "Struct", "Record", "Enum", "Delegate", "API"];
  const presentations = {
    Interface: ["🐶", "Interfaces", "interfaces"],
    Class: ["🐱", "Classes", "classes"],
    Struct: ["🐾", "Structs", "structs"],
    Record: ["📚", "Records", "records"],
    Enum: ["🌟", "Enums", "enums"],
    Delegate: ["🎀", "Delegates", "delegates"],
    API: ["🌸", "Other types", "other-types"]
  };
  document.querySelectorAll('a[data-publisherstudio-api-kind="Namespace"]').forEach(namespaceLink => {
    const namespaceItem = namespaceLink.closest('li');
    if (!namespaceItem) return;
    const childList = Array.from(namespaceItem.children).find(child => child.tagName === 'UL');
    if (!childList || childList.dataset.publisherstudioGrouped === 'true') return;
    const items = Array.from(childList.children).filter(item => {
      const link = Array.from(item.children).find(child => child.matches?.('a[data-publisherstudio-api-kind]'));
      return link && link.dataset.publisherstudioApiKind !== 'Namespace';
    });
    if (!items.length) return;
    const buckets = new Map();
    items.forEach(item => {
      const link = Array.from(item.children).find(child => child.matches?.('a[data-publisherstudio-api-kind]'));
      const kind = link?.dataset.publisherstudioApiKind || 'API';
      if (!buckets.has(kind)) buckets.set(kind, []);
      buckets.get(kind).push(item);
    });
    items.forEach(item => item.remove());
    order.filter(kind => buckets.has(kind)).forEach(kind => {
      const [icon, label, key] = presentations[kind] || presentations.API;
      const wrapper = document.createElement('li');
      wrapper.className = `nav-item publisherstudio-api-kind-navigation-group publisherstudio-api-kind-navigation-group--${key}`;
      wrapper.innerHTML = `<div class="publisherstudio-api-kind-navigation-heading"><span aria-hidden="true">${icon}</span><span>${label}</span><span class="publisherstudio-api-kind-navigation-count">${buckets.get(kind).length}</span></div><ul class="nav"></ul>`;
      const list = wrapper.querySelector('ul');
      buckets.get(kind).sort((left, right) => {
        const leftText = left.querySelector(':scope > a')?.textContent || '';
        const rightText = right.querySelector(':scope > a')?.textContent || '';
        return leftText.localeCompare(rightText, undefined, { sensitivity: 'base' });
      }).forEach(item => list.appendChild(item));
      childList.appendChild(wrapper);
    });
    childList.dataset.publisherstudioGrouped = 'true';
  });
})();
</script>
'@
        $updated = [regex]::Replace($updated, '(?i)</body>', $navigationScript + '</body>', 1)
    }

    if ($groupCount -gt 0) {
        [IO.File]::WriteAllText($tocHtmlPath, $updated, [Text.UTF8Encoding]::new($false))
    }
    return $groupCount
}

function Convert-PublisherStudioPrintDocumentLinks {
    param(
        [Parameter(Mandatory)][string]$Html,
        [Parameter(Mandatory)][string]$PagePath,
        [Parameter(Mandatory)][string]$SiteRoot,
        [Parameter(Mandatory)][object]$AnchorMap
    )

    $pageDirectory = Split-Path -Parent $PagePath
    $siteRootFull = [IO.Path]::GetFullPath($SiteRoot).TrimEnd([char[]]@('\', '/'))
    $siteRootPrefix = $siteRootFull + [IO.Path]::DirectorySeparatorChar
    $evaluator = [Text.RegularExpressions.MatchEvaluator]{
        param($match)

        $attribute = $match.Groups['attribute'].Value
        $value = [Net.WebUtility]::HtmlDecode($match.Groups['value'].Value).Trim()
        if ([string]::IsNullOrWhiteSpace($value) -or
            $value.StartsWith('#') -or
            $value.StartsWith('data:', [StringComparison]::OrdinalIgnoreCase) -or
            $value.StartsWith('mailto:', [StringComparison]::OrdinalIgnoreCase) -or
            $value.StartsWith('javascript:', [StringComparison]::OrdinalIgnoreCase) -or
            [Uri]::IsWellFormedUriString($value, [UriKind]::Absolute)) {
            return $match.Value
        }

        $fragment = ''
        $fragmentIndex = $value.IndexOf('#')
        if ($fragmentIndex -ge 0) {
            $fragment = $value.Substring($fragmentIndex)
            $value = $value.Substring(0, $fragmentIndex)
        }
        $queryIndex = $value.IndexOf('?')
        if ($queryIndex -ge 0) { $value = $value.Substring(0, $queryIndex) }
        if ([string]::IsNullOrWhiteSpace($value)) { return $match.Value }

        try { $resolvedPath = [IO.Path]::GetFullPath((Join-Path $pageDirectory ($value.Replace('/', [IO.Path]::DirectorySeparatorChar)))) }
        catch { return $match.Value }
        if (-not $resolvedPath.StartsWith($siteRootPrefix, [StringComparison]::OrdinalIgnoreCase) -and
            -not [string]::Equals($resolvedPath, $siteRootFull, [StringComparison]::OrdinalIgnoreCase)) {
            return $match.Value
        }

        if ($attribute.Equals('href', [StringComparison]::OrdinalIgnoreCase) -and
            [string]::Equals([IO.Path]::GetExtension($resolvedPath), '.html', [StringComparison]::OrdinalIgnoreCase)) {
            $relativeTarget = (Get-PublisherStudioRelativePath -Root $siteRootFull -Path $resolvedPath).Replace('\', '/')
            if ($AnchorMap.ContainsKey($relativeTarget)) {
                $target = '#' + $AnchorMap[$relativeTarget]
                if (-not [string]::IsNullOrWhiteSpace($fragment)) {
                    $target += '-' + [Uri]::UnescapeDataString($fragment.TrimStart([char]'#'))
                }
                return $attribute + '="' + $target + '"'
            }
        }

        if (Test-Path -LiteralPath $resolvedPath -PathType Leaf) {
            return $attribute + '="' + (ConvertTo-PortableFileUri -Path $resolvedPath) + $fragment + '"'
        }
        return $match.Value
    }

    return [regex]::Replace($Html, '(?<attribute>href|src)\s*=\s*["''](?<value>[^"'']+)["'']', $evaluator, [Text.RegularExpressions.RegexOptions]::IgnoreCase)
}

function New-PublisherStudioHtmlPrintBook {
    param(
        [Parameter(Mandatory)][string]$SiteRoot,
        [Parameter(Mandatory)][string]$DestinationPath,
        [ValidateRange(0, 1000000)][int]$StartIndex = 0,
        [ValidateRange(0, 1000000)][int]$MaximumPages = 0,
        [switch]$SuppressFrontMatter,
        [switch]$FrontMatterOnly,
        [switch]$SuppressPrintCover
    )


    $allPages = @(Get-PublisherStudioPrintPageFiles -SiteRoot $SiteRoot)
    if ($allPages.Count -eq 0) { throw "The DocFX site did not contain printable HTML pages." }
    # Front matter uses the same deterministic source-page ordering and bounded slices as the
    # document body. Rendering an index for every API page in one Chromium print operation
    # exhausted the renderer even when the main document was already chunked.
    # Keep a real array even when the final PDF batch contains a single HTML page.
    # Assigning an if-expression here unwraps singleton pipeline output under StrictMode.
    $pages = @(
        if ($MaximumPages -gt 0) { $allPages | Select-Object -Skip $StartIndex -First $MaximumPages }
        else { $allPages | Select-Object -Skip $StartIndex }
    )
    if ($pages.Count -eq 0) { throw "The requested DocFX print-book slice did not contain any pages (start=$StartIndex; maximum=$MaximumPages; total=$($allPages.Count))." }

    $anchorMap = New-Object 'System.Collections.Generic.Dictionary[string,string]' ([StringComparer]::OrdinalIgnoreCase)
    $pageModels = [System.Collections.Generic.List[object]]::new()
    for ($index = 0; $index -lt $pages.Count; $index++) {
        $page = $pages[$index]
        $relative = (Get-PublisherStudioRelativePath -Root $SiteRoot -Path $page.FullName).Replace('\', '/')
        $anchor = 'publisherstudio-document-{0:D5}' -f (($StartIndex + $index) + 1)
        $anchorMap[$relative] = $anchor
        $html = Get-Content -LiteralPath $page.FullName -Raw -Encoding UTF8
        $title = Get-PublisherStudioHtmlDocumentTitle -Html $html -Fallback $relative
        $body = Get-PublisherStudioHtmlDocumentBody -Html $html
        $isApi = $relative.StartsWith('api/', [StringComparison]::OrdinalIgnoreCase)
        $apiMetadata = if ($isApi) { Get-PublisherStudioApiPageMetadata -Title $title -Html $body } else { $null }
        $apiKind = ''
        $apiDisplayName = ''
        $apiNamespace = ''
        $memberSections = @()
        if ($null -ne $apiMetadata) {
            $apiKind = [string]$apiMetadata.Kind
            $apiDisplayName = [string]$apiMetadata.DisplayName
            $apiNamespace = [string]$apiMetadata.Namespace
            $memberSections = @($apiMetadata.MemberSections)
        }
        $pageModels.Add([pscustomobject]@{
            Path = $page.FullName
            Relative = $relative
            Anchor = $anchor
            Title = $title
            Body = if ($FrontMatterOnly) { '' } else { $body }
            IsApi = $isApi
            ApiKind = $apiKind
            ApiDisplayName = $apiDisplayName
            ApiNamespace = $apiNamespace
            MemberSections = $memberSections
        })
    }

    $destinationDirectory = Split-Path -Parent $DestinationPath
    # Destination directories may be shared by the front matter and multiple browser-PDF chunks.
    # Never delete the parent here: doing so would remove already-rendered chunk PDFs before the
    # managed merge step. Only replace the HTML file this invocation owns.
    New-Item -ItemType Directory -Path $destinationDirectory -Force | Out-Null
    Remove-Item -LiteralPath $DestinationPath -Force -ErrorAction SilentlyContinue

    $builder = [Text.StringBuilder]::new()
    [void]$builder.AppendLine('<!doctype html>')
    [void]$builder.AppendLine('<html lang="en"><head><meta charset="utf-8" />')
    [void]$builder.AppendLine('<meta name="viewport" content="width=device-width, initial-scale=1" />')
    [void]$builder.AppendLine("<title>PublisherStudio $Version complete documentation</title>")
    foreach ($cssFile in @(Get-ChildItem -LiteralPath $SiteRoot -Filter "*.css" -File -Recurse -ErrorAction SilentlyContinue | Sort-Object FullName)) {
        [void]$builder.AppendLine('<link rel="stylesheet" href="' + (ConvertTo-PortableFileUri -Path $cssFile.FullName) + '" />')
    }
    $printStyles = @'
<style>
@page { size: A4 landscape; margin: 9mm 10mm 11mm; }
html, body { background: linear-gradient(180deg, #fff6fb, #fff0f8) !important; color: #4b2159 !important; font-family: "Trebuchet MS", "Segoe UI", Arial, sans-serif !important; font-size: 9.35pt; line-height: 1.38; }
body { margin: 0 !important; max-width: none !important; }
.publisherstudio-print-cover { min-height: 178mm; display: flex; flex-direction: column; justify-content: center; break-after: page; }
.publisherstudio-print-cover::before { content: "🐾 🐱 🐶 PUBLISHERSTUDIO · KAWAII DOCS 2026"; color: #d946ef; font-family: "Segoe UI Emoji", "Segoe UI", sans-serif; font-size: 9pt; font-weight: 800; letter-spacing: .12em; margin-bottom: 12pt; }
.publisherstudio-print-cover h1 { color: #ffffff; text-shadow: 0 1pt 0 rgba(155, 81, 224, .55), 0 0 8pt rgba(236, 72, 153, .18); font-size: 31pt; font-weight: 700; line-height: 1.06; margin: 0 0 12pt; }
.publisherstudio-print-cover p { color: #6b3b79; font-size: 11.5pt; margin: 3pt 0; max-width: 64rem; }
.publisherstudio-print-toc { break-after: page; }
.publisherstudio-print-toc > h1 { border-bottom: 2px solid #d8b4fe; color: #171717; font-size: 24pt; margin: 0 0 13pt; padding-bottom: 6pt; }
.publisherstudio-print-toc-section { margin: 0 0 14pt; }
.publisherstudio-print-toc-section > h2 { color: #323130; font-size: 14pt; margin: 10pt 0 5pt; }
.publisherstudio-print-toc-conceptual { columns: 3; column-gap: 1.35rem; padding-left: 1.2rem; }
.publisherstudio-print-toc-conceptual li { break-inside: avoid; font-size: 8.5pt; line-height: 1.25; margin: 1.2pt 0; }
.publisherstudio-print-api-overview-link { font-size: 9pt; font-weight: 600; margin: 3pt 0 8pt; }
.publisherstudio-print-toc-namespace { background: linear-gradient(135deg, #fdf4ff, #f0f9ff 72%); border: 1px solid #eadcf8; border-radius: 8pt; break-inside: auto; margin-top: 8pt; padding: 6pt 7pt 7pt; }
.publisherstudio-print-toc-namespace h3 { align-items: center; break-after: avoid; color: #7c3aed; display: flex; font-size: 11pt; gap: 4pt; margin: 0 0 5pt; }
.publisherstudio-print-toc-kind-list { columns: 3; column-gap: 1.25rem; list-style: none; margin: 0; padding: 0; }
.publisherstudio-print-toc-kind-list > li { break-inside: avoid; font-size: 7.8pt; line-height: 1.22; margin: 1.4pt 0; }
.publisherstudio-print-toc-kind { --publisherstudio-api-kind-accent: #8b5cf6; margin-top: 5pt; }
.publisherstudio-print-toc-kind h4 { align-items: center; break-after: avoid; color: var(--publisherstudio-api-kind-accent); display: flex; font-size: 8.5pt; gap: 3pt; margin: 0 0 2pt; }
.publisherstudio-print-toc-kind-icon { font-family: "Segoe UI Emoji", "Segoe UI Symbol", sans-serif; }
.publisherstudio-print-toc-kind-count { background: #fff; border: 1px solid color-mix(in srgb, var(--publisherstudio-api-kind-accent) 22%, #e5e7eb); border-radius: 999px; color: #555; font-size: 6pt; margin-left: 2pt; padding: .5pt 3pt; }
.publisherstudio-print-member-links { display: block; margin-left: 8pt; }
.publisherstudio-print-member-links a { color: #5c5c5c !important; display: inline-block; font-size: 6.8pt; margin-right: 5pt; }
.publisherstudio-print-document { break-before: page; page-break-before: always; }
.publisherstudio-print-document:first-of-type { break-before: auto; page-break-before: auto; }
.publisherstudio-print-workspace { break-before: page; page-break-before: always; }
.publisherstudio-print-api-document { break-before: auto; page-break-before: auto; border-top: 1px solid #e1dfdd; margin-top: 13pt; padding-top: 10pt; }
.publisherstudio-print-api-namespace { border-top: 0; break-before: page !important; page-break-before: always !important; margin-top: 0; padding-top: 0; }
.publisherstudio-print-api-namespace + .publisherstudio-print-api-document { border-top: 0; margin-top: 9pt; }
.publisherstudio-print-source { align-items: baseline; border-bottom: 1px solid #d1d1d1; color: #605e5c; display: flex; font-size: 7.5pt; gap: 1rem; justify-content: space-between; margin-bottom: 8pt; padding-bottom: 4pt; }
.publisherstudio-print-workspace-header { border-bottom-color: #0067b8; color: #4a4a4a; }
.publisherstudio-print-api-breadcrumb { border-bottom-color: #d8b4fe; color: #4a4a4a; }
.publisherstudio-print-api-breadcrumb span:first-child, .publisherstudio-print-workspace-header span:first-child { color: #0067b8; font-weight: 650; }
.publisherstudio-print-content { display: block !important; margin: 0 !important; max-width: none !important; opacity: 1 !important; padding: 0 !important; visibility: visible !important; width: auto !important; }
.publisherstudio-print-content .content, .publisherstudio-print-content .markdown, .publisherstudio-print-content .tabGroup > section, .publisherstudio-print-content details, .publisherstudio-print-content details > * { display: block !important; opacity: 1 !important; visibility: visible !important; }
.publisherstudio-print-content nav, .publisherstudio-print-content button, .publisherstudio-print-content .action-list, .publisherstudio-print-content .affix, .publisherstudio-print-content .tabGroup > ul { display: none !important; }
.publisherstudio-print-content h1 { color: #171717 !important; font-size: 20pt; font-weight: 650; line-height: 1.14; margin: 0 0 9pt; }
.publisherstudio-print-api-namespace .publisherstudio-print-content h1 { border-bottom: 3px solid #0067b8; font-size: 24pt; margin-bottom: 12pt; padding-bottom: 7pt; }
.publisherstudio-print-api-document:not(.publisherstudio-print-api-namespace) .publisherstudio-print-content h1 { border-bottom: 1px solid #d2d0ce; font-size: 18pt; padding-bottom: 6pt; }
.publisherstudio-print-content h2 { border-left: 3px solid #0067b8; color: #242424 !important; font-size: 14.5pt; line-height: 1.2; margin: 15pt 0 7pt; padding: 3pt 0 3pt 7pt; }
.publisherstudio-print-content h3 { color: #323130 !important; font-size: 11.5pt; line-height: 1.25; margin: 11pt 0 5pt; }
.publisherstudio-print-content h4, .publisherstudio-print-content h5 { color: #323130 !important; font-size: 9.8pt; margin: 9pt 0 4pt; }
.publisherstudio-print-content h1, .publisherstudio-print-content h2, .publisherstudio-print-content h3, .publisherstudio-print-content h4 { break-after: avoid; page-break-after: avoid; }
.publisherstudio-print-content p, .publisherstudio-print-content ul, .publisherstudio-print-content ol, .publisherstudio-print-content dl { margin-bottom: 6pt; margin-top: 4pt; }
.publisherstudio-print-content p, .publisherstudio-print-content li { orphans: 3; widows: 3; }
.publisherstudio-print-content li { margin: 1.5pt 0; }
.publisherstudio-print-content dl { display: grid; grid-template-columns: minmax(9rem, 18%) 1fr; column-gap: 9pt; row-gap: 3pt; }
.publisherstudio-print-content dt { color: #0067b8; font-weight: 650; }
.publisherstudio-print-content dd { margin: 0; min-width: 0; }
.publisherstudio-print-content pre, .publisherstudio-print-content code { font-family: Consolas, "Cascadia Mono", monospace !important; overflow-wrap: anywhere !important; white-space: pre-wrap !important; word-break: break-word !important; }
.publisherstudio-print-content pre { background: #f3f2f1 !important; border: 1px solid #d2d0ce; border-left: 4px solid #0078d4; break-inside: auto; font-size: 7.8pt; line-height: 1.28; margin: 6pt 0 8pt; padding: 7pt 8pt !important; }
.publisherstudio-print-content code { font-size: .92em; }
.publisherstudio-print-content table { border-collapse: collapse; break-inside: auto; font-size: 8.3pt; table-layout: auto; width: 100% !important; }
.publisherstudio-print-content thead { display: table-header-group; }
.publisherstudio-print-content th { background: #f3f2f1 !important; color: #323130; font-weight: 650; }
.publisherstudio-print-content th, .publisherstudio-print-content td { border: 1px solid #d2d0ce; padding: 3.5pt 4.5pt !important; vertical-align: top; }
.publisherstudio-print-content tbody tr:nth-child(even) { background: #faf9f8 !important; }
.publisherstudio-print-content tr, .publisherstudio-print-content img, .publisherstudio-print-content blockquote { break-inside: avoid; }
.publisherstudio-print-content blockquote { background: #f5f9fc; border-left: 4px solid #50a7dc; margin: 7pt 0; padding: 6pt 9pt; }
.publisherstudio-print-content img { height: auto !important; max-height: 176mm !important; max-width: 100% !important; object-fit: contain; }
.publisherstudio-print-content a { color: #0067b8 !important; overflow-wrap: anywhere; text-decoration: none; }
.publisherstudio-print-content a::after { content: none !important; }
.publisherstudio-print-member-link { align-items: center; display: inline-flex !important; gap: 2pt; }
.publisherstudio-print-member-icon { font-family: "Segoe UI Emoji", "Segoe UI Symbol", sans-serif; font-size: 7pt; }
.publisherstudio-print-member-count { background: #eef3f8; border-radius: 999px; color: #4a5562; font-size: 6pt; margin-left: 1pt; padding: .5pt 2.5pt; }
.publisherstudio-print-content .publisherstudio-api-member-panel { --publisherstudio-api-accent: #0067b8; border: 1px solid #cfd8e3; border-left: 4px solid var(--publisherstudio-api-accent); border-radius: 7pt; break-inside: auto; margin: 10pt 0 12pt; overflow: hidden; }
.publisherstudio-print-content .publisherstudio-api-member-panel > h2 { align-items: center; background: color-mix(in srgb, var(--publisherstudio-api-accent) 9%, #fff); border: 0 !important; display: flex; font-size: 13pt !important; gap: 6pt; line-height: 1.15; margin: 0 !important; padding: 6.5pt 8pt !important; }
.publisherstudio-print-content .publisherstudio-api-member-icon { align-items: center; background: color-mix(in srgb, var(--publisherstudio-api-accent) 15%, #fff); border: 1px solid color-mix(in srgb, var(--publisherstudio-api-accent) 28%, #fff); border-radius: 5pt; display: inline-flex; flex: 0 0 auto; font-family: "Segoe UI Emoji", "Segoe UI Symbol", sans-serif; font-size: 11pt; height: 20pt; justify-content: center; width: 20pt; }
.publisherstudio-print-content .publisherstudio-api-member-count { background: #fff; border: 1px solid color-mix(in srgb, var(--publisherstudio-api-accent) 24%, #d2d0ce); border-radius: 999px; color: #4a4a4a; font-size: 7pt; font-weight: 650; margin-left: auto; min-width: 15pt; padding: 2pt 5pt; text-align: center; }
.publisherstudio-print-content .publisherstudio-api-member-panel-body { padding: 4pt 8pt 7pt; }
.publisherstudio-print-content .publisherstudio-api-member-item { border-top: 1px solid #e5e7eb; margin: 0; padding: 6pt 0 3pt; }
.publisherstudio-print-content .publisherstudio-api-member-item:first-child { border-top: 0; }
.publisherstudio-print-content .publisherstudio-api-member-item > h3 { color: color-mix(in srgb, var(--publisherstudio-api-accent) 75%, #242424) !important; margin-top: 1pt; }
.publisherstudio-print-content .publisherstudio-api-member-item-body { min-width: 0; }
.publisherstudio-print-content .publisherstudio-api-neko-note { align-items: center; background: linear-gradient(90deg, #fdf4ff, #eff6ff); border: 1px solid #eadcf8; border-radius: 7pt; color: #5b456d; display: flex; font-size: 7.5pt; gap: 5pt; margin: 0 0 9pt; padding: 4.5pt 7pt; }
.publisherstudio-print-content .publisherstudio-api-neko-mascot { font-family: "Segoe UI Emoji", "Segoe UI Symbol", sans-serif; font-size: 12pt; }
.publisherstudio-print-content .publisherstudio-api-member-panel--constructors .publisherstudio-api-member-item,
.publisherstudio-print-content .publisherstudio-api-member-panel--fields .publisherstudio-api-member-item,
.publisherstudio-print-content .publisherstudio-api-member-panel--properties .publisherstudio-api-member-item,
.publisherstudio-print-content .publisherstudio-api-member-panel--events .publisherstudio-api-member-item,
.publisherstudio-print-content .publisherstudio-api-member-panel--operators .publisherstudio-api-member-item { break-inside: avoid-page; page-break-inside: avoid; }
/* Compact kawaii print surface: cute vectors and text glyphs, never a page-sized raster background. */
body::before, body::after { content: none !important; display: none !important; }
html, body { background: #fff0f8 !important; color: #51285d !important; }
.publisherstudio-print-cover {
  background: #ec4899 !important;
  border: 2px solid #ffffff;
  border-radius: 16pt;
  box-sizing: border-box;
  color: #ffffff !important;
  padding: 20mm;
  position: relative;
}
.publisherstudio-print-cover::after {
  color: rgba(255,255,255,.95);
  content: "✦ ･ﾟ✧ 🐾 🐱 🐶 ✧･ﾟ ✦";
  font-family: "Segoe UI Emoji", "Segoe UI Symbol", sans-serif;
  font-size: 15pt;
  letter-spacing: .16em;
  margin-top: 16pt;
}
.publisherstudio-print-cover::before,
.publisherstudio-print-cover h1,
.publisherstudio-print-cover p { color: #ffffff !important; text-shadow: none !important; }
.publisherstudio-print-toc {
  background: #fff8fc !important;
  border: 1px solid #f3c8df;
  border-radius: 10pt;
  box-sizing: border-box;
  padding: 10pt 12pt;
}
.publisherstudio-print-toc > h1,
.publisherstudio-print-toc-section > h2 {
  background: #d946ef !important;
  border: 0 !important;
  border-radius: 7pt;
  color: #ffffff !important;
  padding: 5pt 8pt;
}
.publisherstudio-print-toc-section > h2 { background: #8b5cf6 !important; }
.publisherstudio-print-toc-namespace { background: #fff7fb !important; border-color: #efc6df !important; }
.publisherstudio-print-toc-namespace h3,
.publisherstudio-print-toc-kind h4 {
  background: #ec4899 !important;
  border-radius: 5pt;
  color: #ffffff !important;
  padding: 3pt 5pt;
}
.publisherstudio-print-toc-kind h4 { background: var(--publisherstudio-api-kind-accent) !important; }
.publisherstudio-print-document {
  background: #fffafd !important;
  border: 1px solid #f1c9df;
  border-radius: 9pt;
  box-shadow: none !important;
  box-sizing: border-box;
  padding: 7pt 8pt 9pt;
  position: relative;
}
.publisherstudio-print-document::before {
  color: #d946ef;
  content: "✦ ･ﾟ✧ 🐾 🐱 🐶 ✧･ﾟ ✦";
  display: block;
  font-family: "Segoe UI Emoji", "Segoe UI Symbol", sans-serif;
  font-size: 7.5pt;
  letter-spacing: .09em;
  margin: 0 0 4pt;
  text-align: right;
}
.publisherstudio-print-source { border-bottom-color: #efb8d5 !important; color: #7a477f !important; }
.publisherstudio-print-api-breadcrumb span:first-child,
.publisherstudio-print-workspace-header span:first-child { color: #c026d3 !important; }
.publisherstudio-print-content h1 {
  background: #ec4899 !important;
  border: 0 !important;
  border-radius: 7pt;
  color: #ffffff !important;
  padding: 6pt 8pt !important;
  text-shadow: none !important;
}
.publisherstudio-print-api-namespace .publisherstudio-print-content h1 { background: #8b5cf6 !important; }
.publisherstudio-print-content h2 {
  background: #fff0f8 !important;
  border-left-color: #ec4899 !important;
  border-radius: 0 5pt 5pt 0;
  color: #6b2d72 !important;
}
.publisherstudio-print-content h3,
.publisherstudio-print-content h4,
.publisherstudio-print-content h5 { color: #6b2d72 !important; }
.publisherstudio-print-content pre { background: #fff7fb !important; border-color: #ecc7dc !important; border-left-color: #8b5cf6 !important; }
.publisherstudio-print-content th { background: #fce7f3 !important; color: #652d6e !important; }
.publisherstudio-print-content tbody tr:nth-child(even) { background: #fff8fc !important; }
.publisherstudio-print-content blockquote { background: #fdf2f8 !important; border-left-color: #ec4899 !important; }
.publisherstudio-print-content a { color: #a21caf !important; }
.publisherstudio-print-content .publisherstudio-api-member-panel {
  background: #fff8fc !important;
  border-color: #ecc7dc !important;
  border-left-color: var(--publisherstudio-api-accent) !important;
  box-shadow: none !important;
}
.publisherstudio-print-content .publisherstudio-api-member-panel > h2 {
  background: var(--publisherstudio-api-accent) !important;
  border-radius: 0 !important;
  color: #ffffff !important;
  text-shadow: none !important;
}
.publisherstudio-print-content .publisherstudio-api-member-panel > h2::after {
  color: #ffffff !important;
  content: "  🐱 🐶 ✨" !important;
  font-family: "Segoe UI Emoji", "Segoe UI Symbol", sans-serif;
}
.publisherstudio-print-content .publisherstudio-api-member-icon,
.publisherstudio-print-content .publisherstudio-api-member-count {
  background: #ffffff !important;
  border-color: rgba(255,255,255,.75) !important;
  color: #7e2f75 !important;
}
.publisherstudio-print-content .publisherstudio-api-member-panel-body,
.publisherstudio-print-content .publisherstudio-api-member-item { background: #fffdfd !important; }
.publisherstudio-print-content .publisherstudio-api-neko-note {
  background: #fce7f3 !important;
  border-color: #efb8d5 !important;
  color: #6b2d72 !important;
}
@media print {
  html, body { print-color-adjust: exact; -webkit-print-color-adjust: exact; }
  body::before, body::after { content: none !important; display: none !important; }
  .publisherstudio-print-document { box-shadow: none !important; }
}
</style>
'@
    [void]$builder.AppendLine($printStyles)
    [void]$builder.AppendLine('</head><body class="publisherstudio-print-book">')
    if (-not $SuppressFrontMatter) {
    if (-not $SuppressPrintCover) {
    [void]$builder.AppendLine('<section class="publisherstudio-print-cover">')
    [void]$builder.AppendLine("<h1>PublisherStudio $Version</h1>")
    [void]$builder.AppendLine('<p>A cozy, practical guide to creating, publishing, recording, and extending projects with PublisherStudio.</p>')
    [void]$builder.AppendLine("<p>&#x1F43E; $($allPages.Count) HTML reference pages · carefully arranged in 2026 · generated $([DateTime]::UtcNow.ToString('u'))</p>")
    [void]$builder.AppendLine('</section>')
    }
    [void]$builder.AppendLine('<section class="publisherstudio-print-toc"><h1>Contents</h1>')
    [void]$builder.AppendLine('<div class="publisherstudio-print-toc-section"><h2>Create, publish, and understand PublisherStudio</h2><ol class="publisherstudio-print-toc-conceptual">')
    foreach ($page in @($pageModels | Where-Object { -not $_.IsApi })) {
        [void]$builder.AppendLine('<li><a href="#' + $page.Anchor + '">' + (ConvertTo-PublisherStudioHtml $page.Title) + '</a></li>')
    }
    [void]$builder.AppendLine('</ol></div>')
    [void]$builder.AppendLine('<div class="publisherstudio-print-toc-section publisherstudio-print-toc-api"><h2>&#x1F431; API reference</h2>')
    $apiPages = @($pageModels | Where-Object { $_.IsApi })
    $apiOverview = @($apiPages | Where-Object { $_.Relative -eq 'api/index.html' } | Select-Object -First 1)
    if ($apiOverview.Count -gt 0) {
        [void]$builder.AppendLine('<p class="publisherstudio-print-api-overview-link"><a href="#' + $apiOverview[0].Anchor + '">&#x1F338; ' + (ConvertTo-PublisherStudioHtml $apiOverview[0].Title) + '</a></p>')
    }

    $namespaceNames = [System.Collections.Generic.List[string]]::new()
    $namespaceSeen = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($page in $apiPages) {
        if ($page.Relative -eq 'api/index.html') { continue }
        $namespaceName = if ($page.ApiKind -eq 'Namespace') {
            if ([string]::IsNullOrWhiteSpace($page.ApiNamespace)) { $page.ApiDisplayName } else { $page.ApiNamespace }
        }
        elseif ([string]::IsNullOrWhiteSpace($page.ApiNamespace)) { 'Other API' }
        else { $page.ApiNamespace }
        if ($namespaceSeen.Add($namespaceName)) { $namespaceNames.Add($namespaceName) }
    }

    foreach ($namespaceName in $namespaceNames) {
        $namespacePage = @($apiPages | Where-Object {
            $_.ApiKind -eq 'Namespace' -and
            ((-not [string]::IsNullOrWhiteSpace($_.ApiNamespace) -and $_.ApiNamespace -eq $namespaceName) -or
             ([string]::IsNullOrWhiteSpace($_.ApiNamespace) -and $_.ApiDisplayName -eq $namespaceName))
        } | Select-Object -First 1)
        $namespaceHeading = if ($namespacePage.Count -gt 0) {
            '<a href="#' + $namespacePage[0].Anchor + '">&#x1F431; ' + (ConvertTo-PublisherStudioHtml $namespaceName) + '</a>'
        }
        else { '&#x1F431; ' + (ConvertTo-PublisherStudioHtml $namespaceName) }
        [void]$builder.AppendLine('<section class="publisherstudio-print-toc-namespace"><h3>' + $namespaceHeading + '</h3>')

        $namespaceTypes = @($apiPages | Where-Object {
            $_.Relative -ne 'api/index.html' -and $_.ApiKind -ne 'Namespace' -and
            ((-not [string]::IsNullOrWhiteSpace($_.ApiNamespace) -and $_.ApiNamespace -eq $namespaceName) -or
             ([string]::IsNullOrWhiteSpace($_.ApiNamespace) -and $namespaceName -eq 'Other API'))
        })
        $kindNames = @($namespaceTypes | ForEach-Object { [string]$_.ApiKind } | Sort-Object -Unique)
        $kindModels = foreach ($kindName in $kindNames) {
            $presentation = Get-PublisherStudioApiKindPresentation -Kind $kindName
            [pscustomobject]@{ Kind = $kindName; Presentation = $presentation }
        }
        foreach ($kindModel in @($kindModels | Sort-Object { [int]$_.Presentation.Order })) {
            $kindPages = @($namespaceTypes | Where-Object { $_.ApiKind -eq $kindModel.Kind } | Sort-Object ApiDisplayName)
            if ($kindPages.Count -eq 0) { continue }
            $presentation = $kindModel.Presentation
            [void]$builder.AppendLine('<section class="publisherstudio-print-toc-kind publisherstudio-print-toc-kind--' + (ConvertTo-PublisherStudioHtml ([string]$presentation.Key)) + '" style="--publisherstudio-api-kind-accent:' + [string]$presentation.Accent + ';"><h4><span class="publisherstudio-print-toc-kind-icon" aria-hidden="true">' + [string]$presentation.IconHtml + '</span><span>' + (ConvertTo-PublisherStudioHtml ([string]$presentation.Label)) + '</span><span class="publisherstudio-print-toc-kind-count">' + [string]$kindPages.Count + '</span></h4><ul class="publisherstudio-print-toc-kind-list">')
            foreach ($page in $kindPages) {
                [void]$builder.Append('<li><a href="#' + $page.Anchor + '">' + (ConvertTo-PublisherStudioHtml $page.ApiDisplayName) + '</a>')
                if (@($page.MemberSections).Count -gt 0) {
                    [void]$builder.Append('<span class="publisherstudio-print-member-links">')
                    foreach ($section in @($page.MemberSections)) {
                        [void]$builder.Append('<a class="publisherstudio-print-member-link publisherstudio-print-member-link--' + (ConvertTo-PublisherStudioHtml ([string]$section.Key)) + '" href="#' + $page.Anchor + '-' + (ConvertTo-PublisherStudioHtml ([string]$section.Id)) + '"><span class="publisherstudio-print-member-icon" aria-hidden="true">' + [string]$section.IconHtml + '</span>' + (ConvertTo-PublisherStudioHtml ([string]$section.Name)) + ' <span class="publisherstudio-print-member-count">' + [string]$section.Count + '</span></a>')
                    }
                    [void]$builder.Append('</span>')
                }
                [void]$builder.AppendLine('</li>')
            }
            [void]$builder.AppendLine('</ul></section>')
        }
        [void]$builder.AppendLine('</section>')
    }
    [void]$builder.AppendLine('</div></section>')
    }

    if (-not $FrontMatterOnly) {
    foreach ($page in $pageModels) {
        $body = [string]$page.Body
        $body = [regex]::Replace($body, '(?i)\s+hidden(?:\s*=\s*(?:"hidden"|''hidden''|hidden))?', '')
        $body = [regex]::Replace($body, '(?i)<details\b(?![^>]*\bopen\b)', '<details open')
        $body = Convert-PublisherStudioPrintDocumentAnchors -Html $body -PageAnchor $page.Anchor
        $body = Convert-PublisherStudioPrintDocumentLinks -Html $body -PagePath $page.Path -SiteRoot $SiteRoot -AnchorMap $anchorMap
        $diagramPattern = '(?s)<div class="publisherstudio-mermaid-diagram" data-docs-mermaid-source>.*?</div>'
        $diagramSources = [regex]::Matches($body, $diagramPattern)
        if ($diagramSources.Count -gt 0) {
            $diagrams = $script:printMermaidDiagrams[$page.Relative]
            if ($null -eq $diagrams -or $diagrams.Count -ne $diagramSources.Count) {
                throw "The print book is missing validated Mermaid diagrams for $($page.Relative)."
            }
            for ($index = $diagramSources.Count - 1; $index -ge 0; $index--) {
                $source = $diagramSources[$index]
                $diagram = '<div class="publisherstudio-mermaid-diagram">' + $diagrams[$index] + '</div>'
                $body = $body.Remove($source.Index, $source.Length).Insert($source.Index, $diagram)
            }
        }
        if ($page.IsApi) {
            $kindClass = ([string]$page.ApiKind).ToLowerInvariant()
            $documentClass = 'publisherstudio-print-document publisherstudio-print-api-document publisherstudio-print-api-' + $kindClass
        }
        else {
            $documentClass = 'publisherstudio-print-document publisherstudio-print-workspace'
        }
        [void]$builder.AppendLine('<section class="' + $documentClass + '" id="' + $page.Anchor + '">')
        if ($page.IsApi) {
            $namespaceLabel = if ([string]::IsNullOrWhiteSpace($page.ApiNamespace)) { 'PublisherStudio API' } else { [string]$page.ApiNamespace }
            [void]$builder.AppendLine('<div class="publisherstudio-print-source publisherstudio-print-api-breadcrumb"><span>&#x1F43E; API reference / ' + (ConvertTo-PublisherStudioHtml $namespaceLabel) + '</span><span>' + (ConvertTo-PublisherStudioHtml $page.Relative) + '</span></div>')
        }
        else {
            [void]$builder.AppendLine('<div class="publisherstudio-print-source publisherstudio-print-workspace-header"><span>&#x2728; PublisherStudio ' + (ConvertTo-PublisherStudioHtml $Version) + ' / Documentation workspace</span><span>' + (ConvertTo-PublisherStudioHtml $page.Relative) + '</span></div>')
        }
        [void]$builder.AppendLine('<article class="publisherstudio-print-content">' + $body + '</article>')
        [void]$builder.AppendLine('</section>')
    }
    }

    if (($pageModels | Where-Object { $_.Body -match '<div\b[^>]*\bdata-docs-mermaid-source' } | Select-Object -First 1)) {
        [void]$builder.AppendLine('<style>.publisherstudio-mermaid-diagram{break-inside:avoid;margin:1em 0}.publisherstudio-mermaid-diagram>svg{display:block;height:auto;max-width:100%;margin:auto}</style>')
    }
    [void]$builder.AppendLine('</body></html>')
    [IO.File]::WriteAllText($DestinationPath, $builder.ToString(), [Text.UTF8Encoding]::new($false))
    return $pageModels.Count
}

. (Join-Path $PSScriptRoot 'ProcessArguments.Common.ps1')

function Stop-PortableProcessTree {
    param([Parameter(Mandatory)][Diagnostics.Process]$Process)

    try {
        $killTreeMethod = $Process.GetType().GetMethod('Kill', [Type[]]@([bool]))
        if ($null -ne $killTreeMethod) {
            [void]$killTreeMethod.Invoke($Process, @($true))
            return
        }
    }
    catch { }

    try { $Process.Kill() } catch { }
}

function Stop-PublisherStudioDocumentationBrowserProfileProcesses {
    param([Parameter(Mandatory)][string]$ProfileRoot)

    # Browser children sometimes outlive the parent process. Kill only processes whose command line
    # contains this build's unique temporary profile path, so a developer's normal browser session
    # is never targeted.
    try {
        if ([Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Windows)) {
            foreach ($candidate in @(Get-CimInstance -ClassName Win32_Process -ErrorAction SilentlyContinue)) {
                $commandLine = [string]$candidate.CommandLine
                if (-not [string]::IsNullOrWhiteSpace($commandLine) -and $commandLine.IndexOf($ProfileRoot, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                    try { Stop-Process -Id ([int]$candidate.ProcessId) -Force -ErrorAction SilentlyContinue } catch { }
                }
            }
        }
        else {
            $psPath = if (Test-Path -LiteralPath '/bin/ps' -PathType Leaf) { '/bin/ps' } else { 'ps' }
            foreach ($line in @(& $psPath '-axo' 'pid=,command=' 2>$null)) {
                if ([string]$line -notmatch '^\s*(\d+)\s+(.*)$') { continue }
                $pidValue = 0
                if (-not [int]::TryParse([string]$Matches[1], [ref]$pidValue) -or $pidValue -le 1 -or $pidValue -eq $PID) { continue }
                $commandLine = [string]$Matches[2]
                if ($commandLine.IndexOf($ProfileRoot, [StringComparison]::Ordinal) -lt 0) { continue }
                try { & /bin/kill -TERM $pidValue 2>$null } catch { }
                Start-Sleep -Milliseconds 150
                try { & /bin/kill -KILL $pidValue 2>$null } catch { }
            }
        }
    }
    catch { }
}

# The browser's native Win32 file writer does not consistently honor long-path opt-in, even
# when PowerShell/.NET can create the directory. Fail before an 8-minute browser timeout if
# an Edge output/profile path has no safe room for its internally generated cache filenames.
function Assert-PublisherStudioBrowserPdfPaths {
    param(
        [Parameter(Mandatory)][string]$PdfPath,
        [Parameter(Mandatory)][string]$ProfileCacheRoot
    )

    $fullPdfPath = [IO.Path]::GetFullPath($PdfPath)
    $pdfParent = [IO.Path]::GetDirectoryName($fullPdfPath)
    if (-not (Test-Path -LiteralPath $pdfParent -PathType Container)) {
        throw "Browser PDF output directory does not exist: $pdfParent"
    }
    if ([Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Windows)) {
        # Edge may append 80+ characters under its profile cache. Its --print-to-pdf
        # writer also fails above classic MAX_PATH despite a successful process exit.
        if ($fullPdfPath.Length -gt 240 -or $ProfileCacheRoot.Length -gt 170) {
            throw "Browser PDF path preflight failed on Windows (output=$($fullPdfPath.Length) chars, profile cache=$($ProfileCacheRoot.Length) chars). Move the repository/build cache to a shorter path or set FUTURE2_BUILD_STORAGE_ROOT / FUTURE2_DOCUMENTATION_CACHE_ROOT before the build. Output: $fullPdfPath"
        }
    }
}

function Invoke-PublisherStudioBrowserPdf {
    param(
        [Parameter(Mandatory)][string]$BrowserPath,
        [Parameter(Mandatory)][string]$HtmlPath,
        [Parameter(Mandatory)][string]$PdfPath,
        [Parameter(Mandatory)][string]$WorkingRoot,
        [long]$MinimumBytes = 1048576,
        [string]$ContextLabel = 'documentation PDF'
    )

    Remove-Item -LiteralPath $PdfPath -Force -ErrorAction SilentlyContinue
    $inputUri = ConvertTo-PortableFileUri -Path $HtmlPath
    $diagnostics = [System.Collections.Generic.List[string]]::new()
    # Isolated Chromium user-data profiles follow the repository documentation cache, not OS temp.
    $profileParentRoot = Join-Path $documentationToolCacheRoot 'browser-profiles'
    New-Item -ItemType Directory -Path $profileParentRoot -Force | Out-Null
    $windowsHost = [Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Windows)
    $lastExitCode = -1
    $renderProfiles = @(
        [pscustomobject]@{ Name = "tagged"; AccessibilityMode = "tagged-pdf-required"; ExtraFlags = @("--export-tagged-pdf", "--generate-pdf-document-outline") },
        [pscustomobject]@{ Name = "compatibility"; AccessibilityMode = "html-accessibility-fallback"; ExtraFlags = @() }
    )
    # On constrained hosts do not multiply a sick renderer by retrying the legacy headless engine.
    # The outer chunk retry will instead recycle the entire renderer with a fresh isolated profile.
    $headlessModes = if ($documentationLowMemoryMode) { @("--headless=new") } else { @("--headless=new", "--headless") }

    foreach ($renderProfile in $renderProfiles) {
        foreach ($headlessMode in $headlessModes) {
            Remove-Item -LiteralPath $PdfPath -Force -ErrorAction SilentlyContinue
            # Keep Chromium's volatile profile outside the print-book directory. Chromium child
            # processes can retire profile files asynchronously, which makes recursive Remove-Item
            # race with disappearing files on Windows PowerShell.
            $profileDirectory = "p" + [Guid]::NewGuid().ToString('N')
            $profileRoot = Join-Path $profileParentRoot $profileDirectory
            $renderPdfPath = $PdfPath
            if ($windowsHost -and (
                [IO.Path]::GetFullPath($PdfPath).Length -gt 240 -or (Join-Path $profileRoot 'c').Length -gt 170
            )) {
                # Only Chromium needs short native paths. The validated PDF still goes
                # into the requested durable cache, including on another drive.
                $userTempRoot = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Temp'
                $profileRoot = Join-Path $userTempRoot $profileDirectory
                $renderPdfPath = Join-Path $profileRoot 'print.pdf'
                Write-Host "Using short Windows Chromium paths for this documentation PDF render." -ForegroundColor DarkCyan
            }

            $profileCacheRoot = Join-Path $profileRoot 'c'
            $profileCrashRoot = Join-Path $profileRoot 'd'
            try {
                New-Item -ItemType Directory -Path $profileCacheRoot -Force | Out-Null
                New-Item -ItemType Directory -Path $profileCrashRoot -Force | Out-Null
                Assert-PublisherStudioBrowserPdfPaths -PdfPath $renderPdfPath -ProfileCacheRoot $profileCacheRoot
                $arguments = @(
                    $headlessMode,
                    "--disable-gpu",
                    "--disable-extensions",
                    "--disable-dev-shm-usage",
                    "--disable-background-mode",
                    "--disable-background-networking",
                    "--disable-background-timer-throttling",
                    "--disable-component-update",
                    "--disable-renderer-backgrounding",
                    "--disable-sync",
                    "--disable-breakpad",
                    "--disable-crash-reporter",
                    "--no-service-autorun",
                    "--no-first-run",
                    "--no-default-browser-check",
                    "--disk-cache-dir=$profileCacheRoot",
                    "--crash-dumps-dir=$profileCrashRoot",
                    "--allow-file-access-from-files",
                    "--hide-scrollbars",
                    "--run-all-compositor-stages-before-draw",
                    "--virtual-time-budget=180000",
                    "--js-flags=--max-old-space-size=$browserJavaScriptHeapMb",
                    "--disable-features=BackForwardCache,CalculateNativeWinOcclusion,MediaRouter,OptimizationHints,Translate,msEdgeStartupBoost,msEdgeBackgroundMode",
                    "--print-to-pdf-no-header",
                    "--no-pdf-header-footer"
                ) + @($renderProfile.ExtraFlags) + @(
                    "--user-data-dir=$profileRoot",
                    "--print-to-pdf=$renderPdfPath",
                    $inputUri
                )
                $processInfo = [Diagnostics.ProcessStartInfo]::new()
                $processInfo.FileName = $BrowserPath
                $processInfo.UseShellExecute = $false
                $processInfo.RedirectStandardOutput = $true
                $processInfo.RedirectStandardError = $true
                Set-PortableProcessArguments -StartInfo $processInfo -Arguments @($arguments)
                $process = [Diagnostics.Process]::new()
                $process.StartInfo = $processInfo
                [void]$process.Start()
                $stdoutTask = $process.StandardOutput.ReadToEndAsync()
                $stderrTask = $process.StandardError.ReadToEndAsync()
                # Chromium/Edge can finish --print-to-pdf yet keep the browser process alive for the
                # full timeout because background/profile processes remain attached. Observe the PDF itself while
                # the process is running; once a complete %%EOF-bearing file has remained stable for several
                # checks, the render is complete and the lingering browser tree can be closed immediately.
                $pdfCompletedBeforeProcessExit = $false
                $processDeadline = [DateTime]::UtcNow.AddMilliseconds($browserPdfTimeoutMilliseconds)
                $nextProgressReport = [DateTime]::UtcNow.AddSeconds(5)
                $liveLastObservedLength = -1L
                $liveStableLengthChecks = 0
                while (-not $process.HasExited -and [DateTime]::UtcNow -lt $processDeadline) {
                    $livePdfFile = Get-Item -LiteralPath $renderPdfPath -ErrorAction SilentlyContinue
                    if ($null -ne $livePdfFile -and $livePdfFile.Length -ge $MinimumBytes) {
                        if ([long]$livePdfFile.Length -eq $liveLastObservedLength) {
                            $liveStableLengthChecks++
                        }
                        else {
                            $liveLastObservedLength = [long]$livePdfFile.Length
                            $liveStableLengthChecks = 0
                        }
                        if ($liveStableLengthChecks -ge 4 -and (Test-PublisherStudioCompletePdf -Path $renderPdfPath -MinimumBytes $MinimumBytes)) {
                            $pdfCompletedBeforeProcessExit = $true
                            break
                        }
                    }
                    if ([DateTime]::UtcNow -ge $nextProgressReport) {
                        $observedBytes = if ($null -ne $livePdfFile) { [long]$livePdfFile.Length } else { 0L }
                        Write-Host ("Printing {0}: active ({1}, {2}); PDF={3:n0} bytes, elapsed={4:n0}s." -f $ContextLabel,$renderProfile.Name,$headlessMode,$observedBytes,($browserPdfTimeoutMilliseconds / 1000.0 - ($processDeadline - [DateTime]::UtcNow).TotalSeconds)) -ForegroundColor DarkCyan
                        $nextProgressReport = [DateTime]::UtcNow.AddSeconds(5)
                    }
                    Start-Sleep -Milliseconds 500
                }
                if ($pdfCompletedBeforeProcessExit) {
                    Stop-PortableProcessTree -Process $process
                    try { $process.WaitForExit() } catch { }
                    $lastExitCode = 0
                    $diagnostics.Add("Browser PDF output reached a complete stable state before the browser process exited; the lingering renderer was terminated after PDF validation.")
                }
                elseif (-not $process.HasExited) {
                    Stop-PortableProcessTree -Process $process
                    try { $process.WaitForExit() } catch { }
                    $lastExitCode = -2
                    $diagnostics.Add("Browser PDF renderer exceeded the configured timeout of $browserPdfTimeoutMilliseconds ms and was terminated.")
                }
                else {
                    try { $process.WaitForExit() } catch { }
                    $lastExitCode = [int]$process.ExitCode
                }
                Stop-PublisherStudioDocumentationBrowserProfileProcesses -ProfileRoot $profileRoot
                $output = @()
                # Browser child processes may retain pipe handles after a forced termination.
                # Preserve diagnostics, but never block the build indefinitely draining them.
                try {
                    if ($stdoutTask.Wait(3000)) { $output += @(([string]$stdoutTask.Result -split "`r?`n") | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }) }
                    else { $diagnostics.Add('Browser stdout stream was still open after process termination.') }
                }
                catch { $diagnostics.Add("Browser stdout collection failed: $($_.Exception.Message)") }
                try {
                    if ($stderrTask.Wait(3000)) { $output += @(([string]$stderrTask.Result -split "`r?`n") | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }) }
                    else { $diagnostics.Add('Browser stderr stream was still open after process termination.') }
                }
                catch { $diagnostics.Add("Browser stderr collection failed: $($_.Exception.Message)") }
                $process.Dispose()
                foreach ($line in $output) {
                    $safeLine = [regex]::Replace([string]$line, '(?i)\berror\s*:', 'diagnostic:')
                    if (-not [string]::IsNullOrWhiteSpace($safeLine)) { $diagnostics.Add($safeLine) }
                }
                $lastObservedLength = -1L
                $stableLengthChecks = 0
                $postRenderPollCount = [Math]::Max(8, [int][Math]::Ceiling($browserPdfPostRenderStabilityMilliseconds / 500.0))
                for ($attempt = 0; $attempt -lt $postRenderPollCount; $attempt++) {
                    $pdfFile = Get-Item -LiteralPath $renderPdfPath -ErrorAction SilentlyContinue
                    if ($null -ne $pdfFile -and $pdfFile.Length -gt 0) {
                        if ($pdfFile.Length -eq $lastObservedLength) {
                            $stableLengthChecks++
                        }
                        else {
                            $lastObservedLength = [long]$pdfFile.Length
                            $stableLengthChecks = 0
                        }
                        if ($stableLengthChecks -ge 4) { break }
                    }
                    Start-Sleep -Milliseconds 500
                }
                if (Test-PublisherStudioCompletePdf -Path $renderPdfPath -MinimumBytes $MinimumBytes) {
                    if ($lastExitCode -ne 0) {
                        $diagnostics.Add("The browser returned exit code $lastExitCode after writing a valid PDF candidate; PublisherStudio accepted the validated file.")
                    }
                    if ($renderPdfPath -ne $PdfPath) {
                        Move-Item -LiteralPath $renderPdfPath -Destination $PdfPath -Force -ErrorAction Stop
                    }
                    return [pscustomobject]@{
                        Succeeded = $true
                        ExitCode = $lastExitCode
                        Diagnostics = @($diagnostics)
                        HeadlessMode = $headlessMode
                        RenderMode = [string]$renderProfile.Name
                        AccessibilityMode = [string]$renderProfile.AccessibilityMode
                    }
                }

                $candidate = Get-Item -LiteralPath $renderPdfPath -ErrorAction SilentlyContinue
                if ($null -ne $candidate) {
                    $diagnostics.Add("Browser renderer '$($renderProfile.Name)' wrote an invalid or incomplete PDF candidate ($($candidate.Length) bytes); retrying with the next renderer profile.")
                }
                elseif ($lastExitCode -eq 0) {
                    $diagnostics.Add("Browser renderer '$($renderProfile.Name)' exited successfully but produced no PDF; retrying with the next renderer profile.")
                }
            }
            finally {
                Stop-PublisherStudioDocumentationBrowserProfileProcesses -ProfileRoot $profileRoot
                Remove-PublisherStudioTemporaryPath -Path $profileRoot -Attempts 8 -DelayMilliseconds 250
            }
        }
    }

    return [pscustomobject]@{ Succeeded = $false; ExitCode = $lastExitCode; Diagnostics = @($diagnostics); HeadlessMode = ""; RenderMode = ""; AccessibilityMode = "unavailable" }
}


function Invoke-PublisherStudioBrowserPdfWithRetry {
    param(
        [Parameter(Mandatory)][string]$BrowserPath,
        [Parameter(Mandatory)][string]$HtmlPath,
        [Parameter(Mandatory)][string]$PdfPath,
        [Parameter(Mandatory)][string]$WorkingRoot,
        [Parameter(Mandatory)][string]$ContextLabel,
        [long]$MinimumBytes = 1048576
    )

    $combinedDiagnostics = [System.Collections.Generic.List[string]]::new()
    $lastResult = $null
    $maximumAttempts = 1 + $browserPdfChunkRetries
    for ($renderAttempt = 1; $renderAttempt -le $maximumAttempts; $renderAttempt++) {
        # Only the active failed candidate is disposable; all verified earlier chunks are durable.
        if (Test-Path -LiteralPath $PdfPath -PathType Leaf) {
            Remove-Item -LiteralPath $PdfPath -Force -ErrorAction Stop
        }
        if ($renderAttempt -gt 1) {
            Write-Host "Retrying $ContextLabel with a fresh isolated browser profile (attempt $renderAttempt of $maximumAttempts)..." -ForegroundColor Yellow
            if ($documentationLowMemoryMode) {
                [GC]::Collect(2, [GCCollectionMode]::Optimized, $true, $true)
                [GC]::WaitForPendingFinalizers()
            }
            Start-Sleep -Milliseconds 500
        }
        try {
            $lastResult = Invoke-PublisherStudioBrowserPdf -BrowserPath $BrowserPath -HtmlPath $HtmlPath -PdfPath $PdfPath -WorkingRoot $WorkingRoot -MinimumBytes $MinimumBytes -ContextLabel $ContextLabel
        }
        catch {
            $combinedDiagnostics.Add("attempt $renderAttempt/${maximumAttempts}: browser renderer threw $($_.Exception.GetType().Name): $($_.Exception.Message)")
            $lastResult = [pscustomobject]@{ Succeeded = $false; ExitCode = -1; Diagnostics = @(); HeadlessMode = ''; RenderMode = ''; AccessibilityMode = 'unavailable' }
        }
        foreach ($line in @($lastResult.Diagnostics)) { $combinedDiagnostics.Add("attempt $renderAttempt/${maximumAttempts}: $line") }
        if ($lastResult.Succeeded -and (Test-PublisherStudioCompletePdf -Path $PdfPath -MinimumBytes $MinimumBytes)) {
            return [pscustomobject]@{ Succeeded = $true; ExitCode = [int]$lastResult.ExitCode; Diagnostics = @($combinedDiagnostics); HeadlessMode = [string]$lastResult.HeadlessMode; RenderMode = [string]$lastResult.RenderMode; AccessibilityMode = [string]$lastResult.AccessibilityMode; AttemptCount = $renderAttempt }
        }
        $combinedDiagnostics.Add("attempt $renderAttempt/${maximumAttempts}: incomplete or missing PDF candidate was rejected; only this chunk will be regenerated.")
        if (Test-Path -LiteralPath $PdfPath -PathType Leaf) {
            Remove-Item -LiteralPath $PdfPath -Force -ErrorAction Stop
        }
    }
    $exitCode = if ($null -ne $lastResult) { [int]$lastResult.ExitCode } else { -1 }
    return [pscustomobject]@{ Succeeded = $false; ExitCode = $exitCode; Diagnostics = @($combinedDiagnostics); HeadlessMode = ''; RenderMode = ''; AccessibilityMode = 'unavailable'; AttemptCount = $maximumAttempts }
}


function Invoke-PublisherStudioChunkedBrowserPdf {
    param(
        [Parameter(Mandatory)][string]$BrowserPath,
        [Parameter(Mandatory)][string]$SiteRoot,
        [Parameter(Mandatory)][string]$PdfPath,
        [Parameter(Mandatory)][string]$WorkingRoot,
        [Parameter(Mandatory)][string]$PackagingTool,
        [Parameter(Mandatory)][int]$TotalPageCount,
        [Parameter(Mandatory)][int]$ChunkPages,
        [Parameter(Mandatory)][string]$ChunkCacheRoot,
        [long]$MinimumBytes = 1048576,
        [switch]$ForceRebuild
    )

    $diagnostics = [System.Collections.Generic.List[string]]::new()
    $chunkRoot = Join-Path $WorkingRoot 'browser-chunks'
    Remove-PublisherStudioTemporaryPath -Path $chunkRoot
    New-Item -ItemType Directory -Path $chunkRoot -Force | Out-Null
    $durableChunkRoot = Join-Path $ChunkCacheRoot ("v2-p{0}-n{1}" -f $ChunkPages,$TotalPageCount)
    New-Item -ItemType Directory -Path $durableChunkRoot -Force | Out-Null
    $chunkPdfs = [System.Collections.Generic.List[string]]::new()
    $renderedChunks = 0
    $reusedChunks = 0
    $totalPdfParts = 1 + [int][Math]::Ceiling($TotalPageCount / [double]$ChunkPages)
    Write-Host ("Documentation PDF rendering queue: 0/{0} validated part(s); source pages={1}, page batch={2}." -f $totalPdfParts,$TotalPageCount,$ChunkPages) -ForegroundColor DarkCyan
    try {
        # Keep browser output durable by documentation hash. A release interrupted after hours of
        # printing can therefore resume at the first missing chunk instead of re-rendering page 1.
        $frontMatterHtml = Join-Path $chunkRoot 'front-matter.html'
        $frontMatterPdf = Join-Path $durableChunkRoot 'front-matter.pdf'
        $indexedPages = New-PublisherStudioHtmlPrintBook -SiteRoot $SiteRoot -DestinationPath $frontMatterHtml -FrontMatterOnly
        $cachedCoverPresent = Test-Path -LiteralPath $frontMatterPdf -PathType Leaf
        if (-not $ForceRebuild -and (Test-PublisherStudioCompletePdf -Path $frontMatterPdf -MinimumBytes 65536)) {
            $reusedChunks++
            Write-Host "Reusing durable documentation PDF cover/index for $indexedPages source pages." -ForegroundColor DarkGreen
        }
        else {
            if ($cachedCoverPresent -and -not $ForceRebuild) {
                Write-Warning "Discarding incomplete cached documentation cover/index; verified source-page chunks remain untouched."
            }
            if ($cachedCoverPresent) { Remove-Item -LiteralPath $frontMatterPdf -Force -ErrorAction Stop }
            Write-Host "Printing complete documentation PDF cover/index for $indexedPages source pages with the installed browser..." -ForegroundColor DarkCyan
            $timer = [Diagnostics.Stopwatch]::StartNew()
            $frontMatterResult = Invoke-PublisherStudioBrowserPdfWithRetry -BrowserPath $BrowserPath -HtmlPath $frontMatterHtml -PdfPath $frontMatterPdf -WorkingRoot $chunkRoot -ContextLabel "documentation PDF cover/index" -MinimumBytes 65536
            $timer.Stop()
            if (-not $frontMatterResult.Succeeded) {
                foreach ($line in @($frontMatterResult.Diagnostics)) { $diagnostics.Add([string]$line) }
                return [pscustomobject]@{ Succeeded = $false; ExitCode = [int]$frontMatterResult.ExitCode; Diagnostics = @($diagnostics); RenderMode = ''; AccessibilityMode = 'unavailable'; ChunkCount = 0; RenderedChunkCount = $renderedChunks; ReusedChunkCount = $reusedChunks }
            }
            $renderedChunks++
            Write-Host ("Completed PDF cover/index in {0:n1}s ({1:n0} bytes)." -f $timer.Elapsed.TotalSeconds,(Get-Item -LiteralPath $frontMatterPdf).Length) -ForegroundColor DarkGreen
        }
        $chunkPdfs.Add($frontMatterPdf)
        Write-Host ("Documentation PDF rendering progress: {0}/{1} validated part(s) (cover/index)." -f $chunkPdfs.Count,$totalPdfParts) -ForegroundColor DarkGreen
        Remove-Item -LiteralPath $frontMatterHtml -Force -ErrorAction SilentlyContinue
        if ($documentationLowMemoryMode) {
            [GC]::Collect(2, [GCCollectionMode]::Optimized, $true, $true)
            [GC]::WaitForPendingFinalizers()
        }

        $chunkNumber = 0
        for ($start = 0; $start -lt $TotalPageCount; $start += $ChunkPages) {
            $chunkNumber++
            $htmlPath = Join-Path $chunkRoot ("chunk-{0:D3}.html" -f $chunkNumber)
            $chunkPdf = Join-Path $durableChunkRoot ("chunk-{0:D3}.pdf" -f $chunkNumber)
            $writtenPages = New-PublisherStudioHtmlPrintBook -SiteRoot $SiteRoot -DestinationPath $htmlPath -StartIndex $start -MaximumPages $ChunkPages -SuppressFrontMatter
            $cachedChunkPresent = Test-Path -LiteralPath $chunkPdf -PathType Leaf
            if (-not $ForceRebuild -and (Test-PublisherStudioCompletePdf -Path $chunkPdf -MinimumBytes 65536)) {
                $reusedChunks++
                Write-Host "Reusing durable documentation PDF chunk $chunkNumber ($writtenPages source pages; start $start of $TotalPageCount)." -ForegroundColor DarkGreen
            }
            else {
                if ($cachedChunkPresent -and -not $ForceRebuild) {
                    Write-Warning "Discarding incomplete cached documentation PDF chunk $chunkNumber; earlier verified chunks remain untouched."
                }
                if ($cachedChunkPresent) { Remove-Item -LiteralPath $chunkPdf -Force -ErrorAction Stop }
                Write-Host "Printing documentation PDF chunk $chunkNumber ($writtenPages source pages; start $start of $TotalPageCount) with the installed browser..." -ForegroundColor DarkCyan
                $timer = [Diagnostics.Stopwatch]::StartNew()
                $result = Invoke-PublisherStudioBrowserPdfWithRetry -BrowserPath $BrowserPath -HtmlPath $htmlPath -PdfPath $chunkPdf -WorkingRoot $chunkRoot -ContextLabel "documentation PDF chunk $chunkNumber" -MinimumBytes 65536
                $timer.Stop()
                if (-not $result.Succeeded) {
                    foreach ($line in @($result.Diagnostics)) { $diagnostics.Add([string]$line) }
                    return [pscustomobject]@{ Succeeded = $false; ExitCode = [int]$result.ExitCode; Diagnostics = @($diagnostics); RenderMode = ''; AccessibilityMode = 'unavailable'; ChunkCount = $chunkNumber; RenderedChunkCount = $renderedChunks; ReusedChunkCount = $reusedChunks }
                }
                $renderedChunks++
                Write-Host ("Completed documentation PDF chunk {0} in {1:n1}s ({2:n0} bytes)." -f $chunkNumber,$timer.Elapsed.TotalSeconds,(Get-Item -LiteralPath $chunkPdf).Length) -ForegroundColor DarkGreen
            }
            $chunkPdfs.Add($chunkPdf)
            Write-Host ("Documentation PDF rendering progress: {0}/{1} validated part(s) ({2}/{3} source-page batch(es))." -f $chunkPdfs.Count,$totalPdfParts,$chunkNumber,($totalPdfParts - 1)) -ForegroundColor DarkGreen
            Remove-Item -LiteralPath $htmlPath -Force -ErrorAction SilentlyContinue
            if ($documentationLowMemoryMode) {
                [GC]::Collect(2, [GCCollectionMode]::Optimized, $true, $true)
                [GC]::WaitForPendingFinalizers()
            }
        }

        Remove-Item -LiteralPath $PdfPath -Force -ErrorAction SilentlyContinue
        # Use a short UTF-8 manifest argument: passing hundreds of absolute PDF paths to
        # Windows PowerShell's native-process launcher can exceed the Windows command-line limit.
        # The ordered durable chunk paths stay in the repository-owned working directory.
        $mergeInputListPath = Join-Path $chunkRoot 'pdf-merge-inputs.txt'
        [IO.File]::WriteAllLines($mergeInputListPath, [string[]]$chunkPdfs.ToArray(), [Text.UTF8Encoding]::new($false))
        $mergeArguments = @('pdf-merge', '--output', $PdfPath, '--input-list', $mergeInputListPath)
        Write-Host "Merging $($chunkPdfs.Count) durable PDF part(s) with LocalGPT.ReleasePackaging ($reusedChunks reused, $renderedChunks rendered this run)..." -ForegroundColor DarkCyan
        $mergeExitCode = -1
        $previousErrorActionPreference = $ErrorActionPreference
        try {
            # Windows PowerShell 5.1 represents redirected native stderr as ErrorRecord objects.
            # Diagnostics alone must not interrupt a successful helper before LASTEXITCODE is read.
            $ErrorActionPreference = 'Continue'
            $mergeOutput = if ([IO.Path]::GetExtension($PackagingTool) -eq '.dll') {
                @(& dotnet $PackagingTool @mergeArguments 2>&1)
            }
            else { @(& $PackagingTool @mergeArguments 2>&1) }
            $mergeExitCode = [int]$LASTEXITCODE
        }
        catch {
            $diagnostics.Add("Managed PDF merge invocation failed: $($_.Exception.Message). Durable chunks were retained for the next attempt.")
            return [pscustomobject]@{ Succeeded = $false; ExitCode = $mergeExitCode; Diagnostics = @($diagnostics); RenderMode = ''; AccessibilityMode = 'unavailable'; ChunkCount = $chunkPdfs.Count; RenderedChunkCount = $renderedChunks; ReusedChunkCount = $reusedChunks }
        }
        finally { $ErrorActionPreference = $previousErrorActionPreference }
        foreach ($line in $mergeOutput) { if (-not [string]::IsNullOrWhiteSpace([string]$line)) { $diagnostics.Add([string]$line) } }
        if ($mergeExitCode -ne 0 -or -not (Test-PublisherStudioCompletePdf -Path $PdfPath -MinimumBytes $MinimumBytes)) {
            $diagnostics.Add("Managed PDF merge failed or produced an incomplete PDF (exit=$mergeExitCode). Durable chunks were retained for the next attempt.")
            return [pscustomobject]@{ Succeeded = $false; ExitCode = $mergeExitCode; Diagnostics = @($diagnostics); RenderMode = ''; AccessibilityMode = 'unavailable'; ChunkCount = $chunkPdfs.Count; RenderedChunkCount = $renderedChunks; ReusedChunkCount = $reusedChunks }
        }
        return [pscustomobject]@{ Succeeded = $true; ExitCode = 0; Diagnostics = @($diagnostics); RenderMode = 'chunked-managed-merge'; AccessibilityMode = 'html-accessibility-fallback'; ChunkCount = $chunkPdfs.Count; RenderedChunkCount = $renderedChunks; ReusedChunkCount = $reusedChunks }
    }
    finally { Remove-PublisherStudioTemporaryPath -Path $chunkRoot }
}

function Resolve-PublisherStudioHomebrew {
    $candidates = [System.Collections.Generic.List[string]]::new()
    $command = Get-Command brew -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($null -ne $command) {
        $commandPath = if (-not [string]::IsNullOrWhiteSpace([string]$command.Source)) { [string]$command.Source } else { [string]$command.Path }
        if (-not [string]::IsNullOrWhiteSpace($commandPath)) { $candidates.Add($commandPath) }
    }
    # VS Code and non-login PowerShell shells on macOS do not always inherit the Homebrew PATH.
    # Probe both canonical Apple-Silicon and Intel Homebrew locations explicitly.
    if ([Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::OSX)) {
        $candidates.Add('/opt/homebrew/bin/brew')
        $candidates.Add('/usr/local/bin/brew')
    }
    foreach ($candidate in $candidates) {
        if ([string]::IsNullOrWhiteSpace($candidate)) { continue }
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { return [IO.Path]::GetFullPath($candidate) }
    }
    return $null
}


function Find-PublisherStudioQpdf {
    $candidates = [System.Collections.Generic.List[string]]::new()
    if (-not [string]::IsNullOrWhiteSpace($env:FUTURE2_DOCUMENTATION_QPDF)) { $candidates.Add($env:FUTURE2_DOCUMENTATION_QPDF) }
    $command = Get-Command qpdf -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($null -ne $command) {
        $commandPath = if (-not [string]::IsNullOrWhiteSpace([string]$command.Source)) { [string]$command.Source } else { [string]$command.Path }
        if (-not [string]::IsNullOrWhiteSpace($commandPath)) { $candidates.Add($commandPath) }
    }
    if ([Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::OSX)) {
        foreach ($candidate in @('/opt/homebrew/bin/qpdf', '/usr/local/bin/qpdf')) { $candidates.Add($candidate) }
        $brewPath = Resolve-PublisherStudioHomebrew
        if (-not [string]::IsNullOrWhiteSpace($brewPath)) {
            $prefixOutput = @(& $brewPath --prefix qpdf 2>$null | Where-Object { -not [string]::IsNullOrWhiteSpace([string]$_) })
            if ($LASTEXITCODE -eq 0 -and $prefixOutput.Count -gt 0) { $candidates.Add((Join-Path ([string]$prefixOutput[-1]) 'bin/qpdf')) }
        }
    }
    foreach ($candidate in $candidates) {
        if ([string]::IsNullOrWhiteSpace($candidate)) { continue }
        try { $fullPath = [IO.Path]::GetFullPath($candidate) } catch { continue }
        if (Test-Path -LiteralPath $fullPath -PathType Leaf) { return $fullPath }
    }
    return $null
}

function Ensure-PublisherStudioQpdf {
    $existing = Find-PublisherStudioQpdf
    if (-not [string]::IsNullOrWhiteSpace($existing)) { return $existing }
    if ($DisablePdfToolProvisioning) { return $null }
    if (-not [Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::OSX)) { return $null }
    $brewPath = Resolve-PublisherStudioHomebrew
    if ([string]::IsNullOrWhiteSpace($brewPath)) { return $null }
    Write-Host "Provisioning Apache-2.0 qpdf through Homebrew for optional documentation-PDF optimization..." -ForegroundColor DarkCyan
    & $brewPath install qpdf | Out-Host
    if ($LASTEXITCODE -ne 0) { return $null }
    return Find-PublisherStudioQpdf
}

function Find-PublisherStudioGhostscript {
    $candidates = [System.Collections.Generic.List[string]]::new()
    if (-not [string]::IsNullOrWhiteSpace($env:PUBLISHERSTUDIO_DOCUMENTATION_PDF_COMPRESSOR)) {
        $candidates.Add($env:PUBLISHERSTUDIO_DOCUMENTATION_PDF_COMPRESSOR)
    }

    foreach ($commandName in @("gswin64c", "gswin32c", "gs")) {
        $command = Get-Command $commandName -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($null -ne $command) {
            $commandPath = if (-not [string]::IsNullOrWhiteSpace([string]$command.Source)) { [string]$command.Source } else { [string]$command.Path }
            if (-not [string]::IsNullOrWhiteSpace($commandPath)) { $candidates.Add($commandPath) }
        }
    }

    if ([Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::OSX)) {
        $brewPath = Resolve-PublisherStudioHomebrew
        if (-not [string]::IsNullOrWhiteSpace($brewPath)) {
            $prefixOutput = @(& $brewPath --prefix ghostscript 2>$null | Where-Object { -not [string]::IsNullOrWhiteSpace([string]$_) })
            if ($LASTEXITCODE -eq 0 -and $prefixOutput.Count -gt 0) {
                $candidates.Add((Join-Path ([string]$prefixOutput[-1]) 'bin/gs'))
            }
        }
    }

    foreach ($programRoot in @($env:ProgramFiles, [Environment]::GetEnvironmentVariable("ProgramFiles(x86)"))) {
        if ([string]::IsNullOrWhiteSpace($programRoot)) { continue }
        $ghostscriptRoot = Join-Path $programRoot "gs"
        if (-not (Test-Path -LiteralPath $ghostscriptRoot -PathType Container)) { continue }
        Get-ChildItem -LiteralPath $ghostscriptRoot -Directory -ErrorAction SilentlyContinue |
            Sort-Object Name -Descending |
            ForEach-Object {
                $candidates.Add((Join-Path $_.FullName "bin/gswin64c.exe"))
                $candidates.Add((Join-Path $_.FullName "bin/gswin32c.exe"))
            }
    }

    $visited = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($candidate in $candidates) {
        if ([string]::IsNullOrWhiteSpace($candidate)) { continue }
        try { $fullPath = [IO.Path]::GetFullPath($candidate) }
        catch { continue }
        if (-not $visited.Add($fullPath)) { continue }
        if (Test-Path -LiteralPath $fullPath -PathType Leaf) { return $fullPath }
    }
    return $null
}

function Ensure-PublisherStudioGhostscript {
    $existing = Find-PublisherStudioGhostscript
    if (-not [string]::IsNullOrWhiteSpace($existing)) { return $existing }
    if ($DisablePdfToolProvisioning) { return $null }
    if (-not [Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::OSX)) { return $null }

    $brewPath = Resolve-PublisherStudioHomebrew
    if ([string]::IsNullOrWhiteSpace($brewPath)) {
        Write-Warning "Homebrew was not found. Automatic Ghostscript provisioning cannot continue. Install Homebrew once, install Ghostscript manually, or set PUBLISHERSTUDIO_DOCUMENTATION_PDF_COMPRESSOR to a compatible gs executable."
        return $null
    }
    Write-Host "Ghostscript is required to keep documentation PDFs compact; provisioning Homebrew ghostscript with $brewPath ..." -ForegroundColor Cyan
    & $brewPath install ghostscript | Out-Host
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "Homebrew failed to install Ghostscript. Run '$brewPath install ghostscript' manually for full diagnostics."
        return $null
    }
    $installed = Find-PublisherStudioGhostscript
    if ([string]::IsNullOrWhiteSpace($installed)) {
        Write-Warning "Homebrew reported success but the Ghostscript executable could not be located."
        return $null
    }
    Write-Host "Documentation PDF compressor ready: $installed" -ForegroundColor Green
    return $installed
}


function Optimize-PublisherStudioPdf {
    param(
        [Parameter(Mandatory)][string]$Path,
        [long]$MinimumBytes = 65536
    )

    $source = Get-Item -LiteralPath $Path -ErrorAction SilentlyContinue
    if ($null -eq $source) {
        return [pscustomobject]@{ Applied = $false; Mode = "none"; BeforeBytes = 0L; AfterBytes = 0L; SavedBytes = 0L; Diagnostic = "PDF was not found." }
    }

    # First let the shared cross-platform packaging helper choose the best available optimizer.
    # It can use qpdf (loss-minimizing structural/image optimization) and Ghostscript when present,
    # while the browser-chunk path normally needs neither tool at all.
    if (-not [string]::IsNullOrWhiteSpace($PackagingTool)) {
        $qpdf = Ensure-PublisherStudioQpdf
        $existingGhostscript = Find-PublisherStudioGhostscript
        $managedTemporary = Join-Path $source.DirectoryName ("." + $source.Name + ".packaging-optimized.pdf")
        Remove-Item -LiteralPath $managedTemporary -Force -ErrorAction SilentlyContinue
        $managedArguments = [System.Collections.Generic.List[string]]::new()
        $managedArguments.Add('pdf-optimize'); $managedArguments.Add('--input'); $managedArguments.Add($source.FullName); $managedArguments.Add('--output'); $managedArguments.Add($managedTemporary)
        if (-not [string]::IsNullOrWhiteSpace($qpdf)) { $managedArguments.Add('--qpdf'); $managedArguments.Add($qpdf) }
        if (-not [string]::IsNullOrWhiteSpace($existingGhostscript)) { $managedArguments.Add('--ghostscript'); $managedArguments.Add($existingGhostscript) }
        $previousErrorActionPreference = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            $managedOutput = if ([IO.Path]::GetExtension($PackagingTool) -eq '.dll') { @(& dotnet $PackagingTool @($managedArguments) 2>&1) } else { @(& $PackagingTool @($managedArguments) 2>&1) }
            $managedExitCode = [int]$LASTEXITCODE
        }
        finally { $ErrorActionPreference = $previousErrorActionPreference }
        $managedOptimized = Get-Item -LiteralPath $managedTemporary -ErrorAction SilentlyContinue
        if ($managedExitCode -eq 0 -and $null -ne $managedOptimized -and $managedOptimized.Length -lt $source.Length -and (Test-PublisherStudioCompletePdf -Path $managedTemporary -MinimumBytes $MinimumBytes)) {
            $before = [long]$source.Length
            $after = [long]$managedOptimized.Length
            Move-Item -LiteralPath $managedTemporary -Destination $source.FullName -Force
            return [pscustomobject]@{ Applied = $true; Mode = 'release-packaging-adaptive'; BeforeBytes = $before; AfterBytes = $after; SavedBytes = ($before - $after); Diagnostic = (@($managedOutput | Select-Object -Last 4) -join ' | ') }
        }
        Remove-Item -LiteralPath $managedTemporary -Force -ErrorAction SilentlyContinue
    }

    $ghostscript = Ensure-PublisherStudioGhostscript
    if ([string]::IsNullOrWhiteSpace($ghostscript)) {
        return [pscustomobject]@{ Applied = $false; Mode = "none"; BeforeBytes = [long]$source.Length; AfterBytes = [long]$source.Length; SavedBytes = 0L; Diagnostic = "Ghostscript is required for oversized documentation-PDF compression. On macOS install Homebrew ghostscript (`brew install ghostscript`) or provide the compressor override." }
    }

    $temporary = Join-Path $source.DirectoryName ("." + $source.Name + ".optimized.pdf")
    Remove-Item -LiteralPath $temporary -Force -ErrorAction SilentlyContinue
    $arguments = @(
        "-dNOPAUSE",
        "-dBATCH",
        "-dSAFER",
        "-sDEVICE=pdfwrite",
        "-dCompatibilityLevel=1.7",
        "-dAutoRotatePages=/None",
        "-dDetectDuplicateImages=true",
        "-dCompressFonts=true",
        "-dSubsetFonts=true",
        "-dCompressPages=true",
        "-dEmbedAllFonts=true",
        "-dPDFSETTINGS=/ebook",
        "-dDownsampleColorImages=true",
        "-dColorImageResolution=150",
        "-dAutoFilterColorImages=false",
        "-dColorImageFilter=/DCTEncode",
        "-dJPEGQ=85",
        "-dDownsampleGrayImages=true",
        "-dGrayImageResolution=150",
        "-dAutoFilterGrayImages=false",
        "-dGrayImageFilter=/DCTEncode",
        "-dDownsampleMonoImages=true",
        "-dMonoImageResolution=300",
        "-sOutputFile=$temporary",
        $source.FullName
    )

    $previousErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = "Continue"
        $output = @(& $ghostscript @arguments 2>&1)
        $exitCode = [int]$LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previousErrorActionPreference
    }

    $optimized = Get-Item -LiteralPath $temporary -ErrorAction SilentlyContinue
    if ($exitCode -eq 0 -and $null -ne $optimized -and $optimized.Length -lt $source.Length -and (Test-PublisherStudioCompletePdf -Path $temporary -MinimumBytes $MinimumBytes)) {
        $before = [long]$source.Length
        $after = [long]$optimized.Length
        Move-Item -LiteralPath $temporary -Destination $source.FullName -Force
        return [pscustomobject]@{ Applied = $true; Mode = "ghostscript-screen-optimized"; BeforeBytes = $before; AfterBytes = $after; SavedBytes = ($before - $after); Diagnostic = "Optimized with $ghostscript" }
    }

    Remove-Item -LiteralPath $temporary -Force -ErrorAction SilentlyContinue
    $tail = @($output | Select-Object -Last 10) -join " | "
    if ([string]::IsNullOrWhiteSpace($tail)) { $tail = "No additional compressor diagnostic was emitted." }
    return [pscustomobject]@{ Applied = $false; Mode = "none"; BeforeBytes = [long]$source.Length; AfterBytes = [long]$source.Length; SavedBytes = 0L; Diagnostic = "Ghostscript exit code $exitCode; $tail" }
}

function Resolve-PublisherStudioNode {
    param(
        [switch]$AllowProvisioning,
        [switch]$PreferCompatibleLts
    )

    $arguments = @{
        CacheRoot = $documentationToolCacheRoot
        Version = $provisionedNodeVersion
        MinimumMajor = $minimumNodeMajor
        MaximumPreferredMajor = $maximumPreferredNodeMajor
    }
    if ($AllowProvisioning) { $arguments.AllowProvisioning = $true }
    if ($PreferCompatibleLts) { $arguments.PreferCompatibleLts = $true }
    return Resolve-PublisherStudioNodeRuntime @arguments
}


function Enter-PublisherStudioDocumentationLock {
    param(
        [Parameter(Mandatory)][string]$Path,
        [int]$TimeoutSeconds = 1800
    )

    $directory = Split-Path -Parent $Path
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
    $deadline = [DateTime]::UtcNow.AddSeconds([Math]::Max(1, $TimeoutSeconds))
    $announced = $false
    while ([DateTime]::UtcNow -lt $deadline) {
        try {
            $stream = [IO.File]::Open($Path, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
            $stream.SetLength(0)
            $payload = [Text.Encoding]::UTF8.GetBytes("pid=$PID;utc=$([DateTime]::UtcNow.ToString('O'));repository=$RepositoryRoot")
            $stream.Write($payload, 0, $payload.Length)
            $stream.Flush()
            return $stream
        }
        catch [IO.IOException] {
            if (-not $announced) {
                Write-Host "Another PublisherStudio documentation build is finishing. Waiting for its workspace lock..." -ForegroundColor Yellow
                $announced = $true
            }
            Start-Sleep -Milliseconds 500
        }
    }

    throw "Timed out waiting for the PublisherStudio documentation workspace lock: $Path"
}

function Wait-PublisherStudioFilesReadable {
    param(
        [Parameter(Mandatory)][string]$Root,
        [int]$Attempts = 20,
        [int]$DelayMilliseconds = 250
    )

    if (-not (Test-Path -LiteralPath $Root -PathType Container)) { return $true }
    for ($attempt = 1; $attempt -le [Math]::Max(1, $Attempts); $attempt++) {
        $blocked = $false
        foreach ($file in @(Get-ChildItem -LiteralPath $Root -File -Recurse -ErrorAction SilentlyContinue)) {
            $stream = $null
            try {
                $stream = [IO.File]::Open($file.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, ([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
            }
            catch [IO.IOException] {
                $blocked = $true
                break
            }
            finally {
                if ($null -ne $stream) { $stream.Dispose() }
            }
        }
        if (-not $blocked) { return $true }
        Start-Sleep -Milliseconds ([Math]::Max(1, $DelayMilliseconds))
    }
    return $false
}

function Test-PublisherStudioTransientDocfxFailure {
    param([AllowNull()][object[]]$Output)
    $text = @($Output | ForEach-Object { [string]$_ }) -join "`n"
    return $text -match '(?i)(being used by another process|process cannot access the file|sharing violation|System\.IO\.IOException|SafeFileHandle\.CreateFile)'
}

function Invoke-PublisherStudioDocfxWithRetry {
    param(
        [Parameter(Mandatory)][string[]]$Arguments,
        [string]$ReadableRoot = "",
        [string]$ResetRootOnRetry = "",
        [int]$Attempts = 4
    )

    $lastResult = $null
    for ($attempt = 1; $attempt -le [Math]::Max(1, $Attempts); $attempt++) {
        if (-not [string]::IsNullOrWhiteSpace($ReadableRoot)) {
            [void](Wait-PublisherStudioFilesReadable -Root $ReadableRoot -Attempts 20 -DelayMilliseconds 250)
        }
        $lastResult = Invoke-PublisherStudioDocfx -Arguments $Arguments
        $transientFailure = Test-PublisherStudioTransientDocfxFailure -Output $lastResult.Output
        if ($lastResult.ExitCode -eq 0 -and -not $transientFailure) { return $lastResult }
        if (-not $transientFailure -or $attempt -ge $Attempts) { return $lastResult }

        $delay = 500 * $attempt
        Write-Warning "DocFX hit a transient Windows file-sharing lock. Retrying attempt $($attempt + 1) of $Attempts after ${delay}ms."
        Start-Sleep -Milliseconds $delay
        if (-not [string]::IsNullOrWhiteSpace($ResetRootOnRetry)) {
            Remove-PublisherStudioTemporaryPath -Path $ResetRootOnRetry -Attempts 8 -DelayMilliseconds 250
        }
    }
    return $lastResult
}

$documentationLockStream = Enter-PublisherStudioDocumentationLock -Path $documentationLockPath
if ($documentationSerializeHeavyStages) {
    $sharedDocumentationResourceLockStream = Enter-PublisherStudioSharedDocumentationResourceLock
}
New-Item -ItemType Directory -Path $documentationWorkRoot -Force | Out-Null

@($manifestPath, $configPath, $PSCommandPath) | ForEach-Object {
    if (Test-Path -LiteralPath $_) { Unblock-File -LiteralPath $_ -ErrorAction SilentlyContinue }
}
Get-ChildItem -LiteralPath $docsRoot -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object {
    Unblock-File -LiteralPath $_.FullName -ErrorAction SilentlyContinue
}

$publishRoots = [System.Collections.Generic.List[string]]::new()
$publishRoots.Add([IO.Path]::GetFullPath($sourceWebRoot))
if (-not [string]::IsNullOrWhiteSpace($OutputWebRoot)) {
    $resolvedOutputWebRoot = [IO.Path]::GetFullPath($OutputWebRoot)
    if (-not $publishRoots.Contains($resolvedOutputWebRoot)) { $publishRoots.Add($resolvedOutputWebRoot) }
}

Remove-Item -LiteralPath $inputRoot -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Path $inputRoot -Force | Out-Null
$assemblyDirectory = Split-Path -Parent $AssemblyPath
Get-ChildItem -LiteralPath $assemblyDirectory -Filter "*.dll" -File -ErrorAction SilentlyContinue | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $inputRoot $_.Name) -Force
}
Get-ChildItem -LiteralPath $assemblyDirectory -Filter "*.xml" -File -ErrorAction SilentlyContinue | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $inputRoot $_.Name) -Force
}
Copy-Item -LiteralPath $AssemblyPath -Destination (Join-Path $inputRoot "PublisherStudio.Web.dll") -Force
$documentationXmlPath = Join-Path $inputRoot "PublisherStudio.Web.xml"
$xmlCommentPolishCount = Write-PublisherStudioPolishedXmlDocumentation -SourcePath $XmlDocumentationPath -DestinationPath $polishedXmlPath
Copy-Item -LiteralPath $polishedXmlPath -Destination $documentationXmlPath -Force
Write-Host "Polished $xmlCommentPolishCount simple XML documentation passage(s) for clearer generated prose."

$indexPath = Join-Path $docsRoot "index.md"
if (Test-Path -LiteralPath $indexPath) {
    $index = Get-Content -LiteralPath $indexPath -Raw -Encoding UTF8
    $index = [regex]::Replace($index, '\*\*Version [^*]+\*\*', "**Version $Version**")
    $index = [regex]::Replace($index, 'PublisherStudio-[0-9]+\.[0-9]+\.[0-9]+\.pdf', $pdfName)
    Set-Utf8TextFileIdempotent -Path $indexPath -Content $index
}

if (Test-Path -LiteralPath $pdfTocPath) {
    $pdfToc = Get-Content -LiteralPath $pdfTocPath -Raw -Encoding UTF8
    $pdfToc = [regex]::Replace($pdfToc, '(?m)^pdfFileName:\s*PublisherStudio-[^\r\n]+\.pdf\s*$', "pdfFileName: $pdfName")
    Set-Utf8TextFileIdempotent -Path $pdfTocPath -Content $pdfToc
}

if (Test-Path -LiteralPath $pdfCoverPath) {
    $cover = Get-Content -LiteralPath $pdfCoverPath -Raw -Encoding UTF8
    $cover = [regex]::Replace($cover, 'PublisherStudio [0-9]+\.[0-9]+\.[0-9]+ Documentation', "PublisherStudio $Version Documentation")
    $cover = [regex]::Replace($cover, 'Version [0-9]+\.[0-9]+\.[0-9]+', "Version $Version")
    Set-Utf8TextFileIdempotent -Path $pdfCoverPath -Content $cover
}

if (Test-Path -LiteralPath $configPath) {
    $configText = Get-Content -LiteralPath $configPath -Raw -Encoding UTF8
    $configText = [regex]::Replace($configText, '"publisherstudioVersion"\s*:\s*"[^"]+"', '"publisherstudioVersion": "' + $Version + '"')
    $configText = [regex]::Replace($configText, '"_appFooter"\s*:\s*"PublisherStudio [^"]+"', '"_appFooter": "PublisherStudio ' + $Version + ' · generated documentation"')
    Set-Utf8TextFileIdempotent -Path $configPath -Content $configText

    $docfxConfig = $configText | ConvertFrom-Json
    if (-not ($docfxConfig.metadata -is [System.Array])) {
        throw "DocFX metadata configuration must be an array for the repository-pinned DocFX version."
    }
    if (@($docfxConfig.build.template) -notcontains "modern") {
        throw "DocFX modern template is required for the PublisherStudio documentation site."
    }
    $metadataConfig = @($docfxConfig.metadata) | Select-Object -First 1
    if ([string]$metadataConfig.namespaceLayout -ne "nested") {
        throw "DocFX namespaceLayout must be nested for the Microsoft Learn-style API hierarchy."
    }
    if ([string]$metadataConfig.memberLayout -ne "samePage") {
        throw "DocFX memberLayout must be samePage so complete XML member documentation stays grouped by type and remains printable."
    }
    $tocText = Get-Content -LiteralPath $tocPath -Raw -Encoding UTF8
    if ($tocText -notmatch '(?m)^\s*href:\s*guide/\s*$' -or $tocText -notmatch '(?m)^\s*href:\s*api/\s*$') {
        throw "The root DocFX TOC must remain navbar-only and reference the guide and API TOCs."
    }
    if (-not (Test-Path -LiteralPath $guideTocPath -PathType Leaf)) {
        throw "The Microsoft Learn-style guide TOC is missing: $guideTocPath"
    }
    $pdfTocText = Get-Content -LiteralPath $pdfTocPath -Raw -Encoding UTF8
    if ($pdfTocText -notmatch '(?m)^\s*href:\s*\.\./guide/toc\.yml\s*$' -or $pdfTocText -notmatch '(?m)^\s*href:\s*\.\./api/toc\.yml\s*$') {
        throw "The dedicated PDF TOC must nest both guide/toc.yml and api/toc.yml."
    }
}

# A prior interrupted build may have left the tiny DocFX link-validation placeholder behind.
# Remove only our own marker-bearing stub; never delete a real authored PDF from the docs tree.
if (Test-PublisherStudioDocfxPdfLinkStub -Path $pdfLinkStubPath) {
    Remove-Item -LiteralPath $pdfLinkStubPath -Force -ErrorAction SilentlyContinue
}
if (-not (Test-Path -LiteralPath $pdfLinkStubPath -PathType Leaf)) {
    New-PublisherStudioDocfxPdfLinkStub -Path $pdfLinkStubPath
    $pdfLinkStubCreated = $true
}

$docfxExecutable = $null
$useManifestTool = $false
function Invoke-PublisherStudioDocfx {
    param([Parameter(Mandatory)][string[]]$Arguments)

    # Keep native DocFX output available for diagnostics, but render interactive progress as
    # bounded normal lines. Carriage-return redraws otherwise flood macOS/Linux terminals, while
    # redirected Unicode bars can become mojibake under Windows/MSBuild.
    $previousErrorActionPreference = $ErrorActionPreference
    $capturedOutput = [System.Collections.Generic.List[string]]::new()
    $progressState = @{}
    $writeEntry = {
        param([object]$Entry)
        $rawLine = [string]$Entry
        $capturedOutput.Add($rawLine)
        foreach ($rawSegment in @($rawLine -split "`r")) {
            if ([string]::IsNullOrWhiteSpace($rawSegment)) { continue }
            $displayLine = [regex]::Replace($rawSegment, '\x1B\[[0-?]*[ -/]*[@-~]', '')
            if ([string]::IsNullOrWhiteSpace($displayLine)) { continue }

            # File-copy redraw counters are terminal-only progress. Their carriage-return records
            # are not stable once redirected and can report impossible totals, so do not print them.
            if ($displayLine -match '^\s*(?:Removed|Copied)\s+\d+\s+of\s+\d+\s+files\b') { continue }

            # Replace Spectre/Playwright download bars with compact numeric milestones. This also
            # strips block characters before Windows code-page conversion can turn them into Ôû... text.
            $downloadMatch = [regex]::Match($displayLine, '\|[^\r\n]*\|\s*(?<percent>\d{1,3})%\s+of\s+(?<size>.+?)\s*$')
            if ($downloadMatch.Success) {
                $percent = [int]$downloadMatch.Groups['percent'].Value
                $size = $downloadMatch.Groups['size'].Value.Trim()
                $key = 'download|' + $size
                $last = if ($progressState.ContainsKey($key)) { [int]$progressState[$key] } else { -100 }
                if ($last -lt 0 -or $percent -eq 100 -or ($percent -ge 95 -and $last -lt 95) -or ($percent - $last -ge 10)) {
                    $progressState[$key] = $percent
                    Write-Host "[DocFX] Tool download: $percent% of $size"
                }
                continue
            }

            # DocFX PDF progress can sit at 98% for a long final merge. Print meaningful movement
            # once, not hundreds of identical redraw records.
            $pdfMatch = [regex]::Match($displayLine, '(?i)(?<name>[^\r\n]*?\.pdf):\s*(?<percent>\d{1,3})%\s*$')
            if ($pdfMatch.Success) {
                $percent = [int]$pdfMatch.Groups['percent'].Value
                $name = $pdfMatch.Groups['name'].Value.Trim()
                $key = 'pdf|' + $name
                $last = if ($progressState.ContainsKey($key)) { [int]$progressState[$key] } else { -100 }
                if ($last -lt 0 -or $percent -eq 100 -or ($percent -ge 95 -and $last -lt 95) -or ($percent - $last -ge 10)) {
                    $progressState[$key] = $percent
                    Write-Host "[DocFX] ${name}: $percent%"
                }
                continue
            }

            # Suppress any remaining progress-bar-only record. Non-progress diagnostics, warnings,
            # build stages, and final status lines continue to pass through unchanged.
            if ($displayLine -match '^\s*\|[^\r\n]*\|\s*\d{1,3}%') { continue }

            $displayLine = [regex]::Replace($displayLine, '(?i)\b(?:fatalerror|error)\s*:', 'diagnostic:')
            Write-Host "[DocFX] $displayLine"
        }
    }
    try {
        $ErrorActionPreference = "Continue"
        if ($script:useManifestTool) {
            & dotnet tool run docfx @Arguments 2>&1 | ForEach-Object { & $writeEntry $_ }
        }
        else {
            & $script:docfxExecutable @Arguments 2>&1 | ForEach-Object { & $writeEntry $_ }
        }
        $exitCode = [int]$LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previousErrorActionPreference
    }

    return [pscustomobject]@{
        ExitCode = $exitCode
        Output = @($capturedOutput.ToArray())
    }
}

function Ensure-PublisherStudioDocfxToolForPdfFallback {
    # Durable HTML can legitimately be restored without restoring the repository-local DocFX tool.
    # A missing/invalid cached PDF must still be able to fall back to the DocFX PDF plug-in. Resolve
    # the command lazily here so Invoke-PublisherStudioDocfx never receives a null command target.
    if ($script:useManifestTool -or -not [string]::IsNullOrWhiteSpace([string]$script:docfxExecutable)) {
        return $true
    }

    if (Test-Path -LiteralPath $script:manifestPath -PathType Leaf) {
        Write-Host "PDF fallback requires DocFX; resolving the repository-local tool now." -ForegroundColor DarkCyan
        & dotnet tool restore --tool-manifest $script:manifestPath
        if ($LASTEXITCODE -eq 0) {
            $script:useManifestTool = $true
            $script:toolSource = "manifest-pdf-fallback"
            return $true
        }
        $script:warnings.Add("Repository-local DocFX restore for PDF fallback failed; trying the isolated tool path.")
    }
    else {
        $script:warnings.Add("DocFX PDF fallback could not find the repository-local tool manifest; trying the isolated pinned tool path instead.")
    }

    New-Item -ItemType Directory -Path $script:fallbackToolRoot -Force | Out-Null
    $script:docfxExecutable = Get-ChildItem -LiteralPath $script:fallbackToolRoot -Recurse -File -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -in @("docfx", "docfx.exe") } |
        Select-Object -First 1 -ExpandProperty FullName
    if ([string]::IsNullOrWhiteSpace([string]$script:docfxExecutable)) {
        & dotnet tool install docfx --tool-path $script:fallbackToolRoot --version 2.78.5
        if ($LASTEXITCODE -eq 0) {
            $script:docfxExecutable = Get-ChildItem -LiteralPath $script:fallbackToolRoot -Recurse -File -ErrorAction SilentlyContinue |
                Where-Object { $_.Name -in @("docfx", "docfx.exe") } |
                Select-Object -First 1 -ExpandProperty FullName
        }
    }

    if (-not [string]::IsNullOrWhiteSpace([string]$script:docfxExecutable)) {
        $script:toolSource = "isolated-tool-path-pdf-fallback"
        return $true
    }

    $script:warnings.Add("DocFX PDF fallback could not resolve a runnable DocFX command after repository-local and isolated-tool restoration attempts.")
    return $false
}


$documentationCacheKey = Get-PublisherStudioDocumentationCacheKey -Assembly $AssemblyPath -Xml $XmlDocumentationPath -Docs $docsRoot -VersionValue $Version
$documentationCacheEntryRoot = Join-Path $documentationPayloadCacheRoot $documentationCacheKey
$documentationCachedSiteRoot = Join-Path $documentationCacheEntryRoot 'site'
$documentationCachedPdfPath = Join-Path $documentationCacheEntryRoot $pdfName
$documentationCacheManifestPath = Join-Path $documentationCacheEntryRoot 'manifest.json'
$documentationCacheManifestData = Restore-PublisherStudioDocumentationHtmlCache `
    -CacheEntryRoot $documentationCacheEntryRoot `
    -CacheSiteRoot $documentationCachedSiteRoot `
    -ManifestPath $documentationCacheManifestPath `
    -DestinationSiteRoot $siteRoot `
    -ExpectedKey $documentationCacheKey `
    -ExpectedVersion $Version
$documentationHtmlCacheReused = $null -ne $documentationCacheManifestData
Remove-PublisherStudioStaleVersionedPdfs -Root $siteRoot -ExpectedPdfName $pdfName
if (-not $documentationHtmlCacheReused) {
    Remove-PublisherStudioTemporaryPath -Path $siteRoot -Attempts 8 -DelayMilliseconds 250
}

Push-Location $RepositoryRoot
try {
    if ($documentationHtmlCacheReused) {
        $toolSource = "durable-cache"
        Write-Host "Skipping DocFX tool restore because validated PublisherStudio HTML was restored from the durable documentation cache." -ForegroundColor DarkCyan
    }
    elseif ((Test-Path -LiteralPath $manifestPath) -and (Test-Path -LiteralPath $configPath)) {
        & dotnet tool restore --tool-manifest $manifestPath
        if ($LASTEXITCODE -eq 0) {
            $useManifestTool = $true
            $toolSource = "manifest"
        }
        else {
            $warnings.Add("Repository-local DocFX restore failed.")
            New-Item -ItemType Directory -Path $fallbackToolRoot -Force | Out-Null
            $docfxExecutable = Get-ChildItem -LiteralPath $fallbackToolRoot -Recurse -File -ErrorAction SilentlyContinue |
                Where-Object { $_.Name -in @("docfx", "docfx.exe") } |
                Select-Object -First 1 -ExpandProperty FullName
            if ([string]::IsNullOrWhiteSpace($docfxExecutable)) {
                & dotnet tool install docfx --tool-path $fallbackToolRoot --version 2.78.5
                if ($LASTEXITCODE -eq 0) {
                    $docfxExecutable = Get-ChildItem -LiteralPath $fallbackToolRoot -Recurse -File -ErrorAction SilentlyContinue |
                        Where-Object { $_.Name -in @("docfx", "docfx.exe") } |
                        Select-Object -First 1 -ExpandProperty FullName
                }
            }
            if (-not [string]::IsNullOrWhiteSpace($docfxExecutable)) { $toolSource = "isolated-tool-path" }
        }
    }

    $docfxAvailable = $useManifestTool -or -not [string]::IsNullOrWhiteSpace($docfxExecutable)
    $metadataSucceeded = $false
    $docfxBuildSucceeded = $false
    if ($documentationHtmlCacheReused) {
        $metadataSucceeded = $true
        $docfxBuildSucceeded = $true
        $documentationMode = "docfx"
        $apiYamlCount = [int]$documentationCacheManifestData.apiYamlCount
        $apiHtmlCount = @(Get-ChildItem -LiteralPath (Join-Path $siteRoot 'api') -Filter '*.html' -File -Recurse -ErrorAction SilentlyContinue).Count
        $apiNavigationGroupCount = [int]$documentationCacheManifestData.apiNavigationGroupCount
        $apiNamespacePageCount = [int]$documentationCacheManifestData.apiNamespacePageCount
        $websiteThemeAssetCount = [int]$documentationCacheManifestData.websiteThemeAssetCount
    }
    elseif ($docfxAvailable) {
        try {
            Remove-Item -LiteralPath $apiRoot -Recurse -Force -ErrorAction SilentlyContinue
            if (-not (Test-Path -LiteralPath $documentationXmlPath -PathType Leaf)) {
                Copy-Item -LiteralPath $polishedXmlPath -Destination $documentationXmlPath -Force
            }
            $metadataResult = Invoke-PublisherStudioDocfxWithRetry -Arguments @("metadata", $configPath) -ReadableRoot $inputRoot -ResetRootOnRetry $apiRoot
            $apiTocPath = Join-Path $apiRoot "toc.yml"
            $apiYamlCount = @(Get-ChildItem -LiteralPath $apiRoot -Filter "*.yml" -File -Recurse -ErrorAction SilentlyContinue).Count
            $metadataSucceeded = $metadataResult.ExitCode -eq 0 -and (Test-Path -LiteralPath $apiTocPath -PathType Leaf) -and $apiYamlCount -gt 1
            if (-not $metadataSucceeded) {
                $metadataTail = @($metadataResult.Output | Select-Object -Last 20) -join " | "
                if ([string]::IsNullOrWhiteSpace($metadataTail)) { $metadataTail = "DocFX returned no metadata diagnostic." }
                $warnings.Add("DocFX metadata extraction did not produce the complete API graph (exit code $($metadataResult.ExitCode)): $metadataTail")
            }
            else {
                $apiIndex = @"
# PublisherStudio API reference

This reference is generated from PublisherStudio.Web.dll and its side-by-side PublisherStudio.Web.xml compiler documentation for version $Version.

The namespace, type, and member pages below are generated by DocFX and are included in the complete versioned PDF.

Use the grouped API navigation to browse namespaces, types, properties, methods, events, and the other generated member sections.
"@
                Set-Content -LiteralPath (Join-Path $apiRoot "index.md") -Value $apiIndex -Encoding utf8

                $apiTocText = Get-Content -LiteralPath $apiTocPath -Raw -Encoding UTF8
                if ($apiTocText -notmatch '(?m)^\s*-\s+name:\s+API overview\s*$') {
                    $itemsMatch = [regex]::Match($apiTocText, '(?m)^items:\s*$')
                    if (-not $itemsMatch.Success) {
                        throw "The generated API TOC did not contain the expected root items node: $apiTocPath"
                    }
                    $updatedApiTocText = $apiTocText.Insert(
                        $itemsMatch.Index + $itemsMatch.Length,
                        "`r`n- name: API overview`r`n  href: index.md")
                    Set-Content -LiteralPath $apiTocPath -Value $updatedApiTocText -Encoding utf8
                }

                $buildResult = Invoke-PublisherStudioDocfxWithRetry -Arguments @("build", $configPath, "--maxParallelism", [string]$docfxBuildMaxParallelism) -ReadableRoot $apiRoot -ResetRootOnRetry $siteRoot
                $apiHtmlRoot = Join-Path $siteRoot "api"
                $apiHtmlCount = @(Get-ChildItem -LiteralPath $apiHtmlRoot -Filter "*.html" -File -Recurse -ErrorAction SilentlyContinue).Count
                $docfxBuildSucceeded = $buildResult.ExitCode -eq 0 -and (Test-Path -LiteralPath (Join-Path $siteRoot "index.html") -PathType Leaf) -and (Test-Path -LiteralPath (Join-Path $apiHtmlRoot "index.html") -PathType Leaf) -and $apiHtmlCount -gt 1
                if ($pdfLinkStubCreated) {
                    Remove-Item -LiteralPath (Join-Path $siteRoot $pdfName) -Force -ErrorAction SilentlyContinue
                }
                if ($docfxBuildSucceeded) {
                    $apiMemberPanelCount = Update-PublisherStudioApiPresentation -SiteRoot $siteRoot
                    if ($apiMemberPanelCount -eq 0) {
                        $warnings.Add("The DocFX site rendered successfully, but no API member panels were generated.")
                    }
                    $apiNavigationGroupCount = Update-PublisherStudioApiNavigation -SiteRoot $siteRoot
                    if ($apiNavigationGroupCount -eq 0) {
                        $warnings.Add("The DocFX site rendered successfully, but no API member-section navigation groups were discovered.")
                    }
                    $apiNamespacePageCount = Repair-PublisherStudioDocfxNamespacePages -SiteRoot $siteRoot
                    if ($apiNamespacePageCount -gt 0) {
                        Write-Host "Materialized $apiNamespacePageCount missing DocFX namespace landing page(s)." -ForegroundColor Green
                        $apiHtmlCount = @(Get-ChildItem -LiteralPath $apiHtmlRoot -Filter "*.html" -File -Recurse -ErrorAction SilentlyContinue).Count
                    }
                    $websiteThemeAssetCount = Install-PublisherStudioWebsiteThemeAssets -SiteRoot $siteRoot
                    if ($websiteThemeAssetCount -eq 0) {
                        $warnings.Add("The DocFX site rendered successfully, but the cache-busted PublisherStudio website theme was not injected into any HTML page.")
                    }
                }
                else {
                    $buildTail = @($buildResult.Output | Select-Object -Last 30) -join " | "
                    if ([string]::IsNullOrWhiteSpace($buildTail)) { $buildTail = "DocFX returned no site-build diagnostic." }
                    $warnings.Add("DocFX site generation did not render the complete API reference (exit code $($buildResult.ExitCode)): $buildTail")
                }
            }
        }
        catch {
            $htmlFailure = "DocFX HTML generation raised an exception: $($_.Exception.Message)"
            $warnings.Add($htmlFailure)
            Write-Warning $htmlFailure
        }
    }
    else {
        $warnings.Add("DocFX was unavailable; deterministic static documentation was generated.")
    }

    if (-not $docfxBuildSucceeded) {
        New-PublisherStudioStaticDocumentation -XmlPath $polishedXmlPath -Destination $siteRoot
        $documentationMode = "static-fallback"
        $apiHtmlCount = @(Get-ChildItem -LiteralPath (Join-Path $siteRoot "api") -Filter "*.html" -File -Recurse -ErrorAction SilentlyContinue).Count
    }
    else {
        $documentationMode = "docfx"
        Copy-Item -LiteralPath $polishedXmlPath -Destination (Join-Path $siteRoot "PublisherStudio.Web.xml") -Force
        $preflightPdfStubPath = Join-Path $siteRoot $pdfName
        if ($pdfLinkStubCreated) {
            Copy-Item -LiteralPath $pdfLinkStubPath -Destination $preflightPdfStubPath -Force
        }
        try {
            $htmlLanguageRepairCount = Repair-PublisherStudioGeneratedHtmlLanguage -SiteRoot $siteRoot
            if ($htmlLanguageRepairCount -gt 0) {
                Write-Host "Normalized html language metadata on $htmlLanguageRepairCount generated documentation page(s)." -ForegroundColor DarkGreen
            }
            Assert-PublisherStudioGeneratedHtmlPreflight -SiteRoot $siteRoot
            $htmlPreflightValidated = $true
        }
        finally {
            if ($pdfLinkStubCreated) {
                Remove-Item -LiteralPath $preflightPdfStubPath -Force -ErrorAction SilentlyContinue
            }
        }
    }

    if ($docfxBuildSucceeded -and $htmlPreflightValidated -and -not $documentationHtmlCacheReused) {
        $cacheManifest = [ordered]@{
            schemaVersion = 3
            cacheKey = $documentationCacheKey
            version = $Version
            product = "PublisherStudio"
            createdAtUtc = [DateTime]::UtcNow.ToString("O")
            apiYamlCount = $apiYamlCount
            apiHtmlCount = $apiHtmlCount
            apiNavigationGroupCount = $apiNavigationGroupCount
            apiNamespacePageCount = $apiNamespacePageCount
            websiteThemeAssetCount = $websiteThemeAssetCount
            htmlPreflightValidated = $htmlPreflightValidated
        }
        Save-PublisherStudioDocumentationHtmlCache -CacheEntryRoot $documentationCacheEntryRoot -SiteRoot $siteRoot -Manifest $cacheManifest
        $documentationCacheManifestData = [pscustomobject]$cacheManifest
        Write-Host "Cached validated PublisherStudio DocFX HTML outside bin/obj so a failed PDF attempt can resume without rebuilding the API site." -ForegroundColor Green
    }

    # Publish the current HTML tree before the long PDF render. This mirrors the proven LocalGPT
    # documentation path: the complete DocFX site is the single authoritative publication tree.
    # Do not special-case or reconstruct the api directory here; doing so can make build-time
    # validation disagree with the final Pages artifact.
    $sourceApiIndex = Join-Path $siteRoot "api\index.html"
    if (-not (Test-Path -LiteralPath $sourceApiIndex -PathType Leaf)) {
        throw "PublisherStudio documentation API entry point is missing before publication: $sourceApiIndex"
    }
    foreach ($publishRoot in $publishRoots) {
        Remove-PublisherStudioTemporaryPath -Path $publishRoot -Attempts 8 -DelayMilliseconds 250
        if (Test-Path -LiteralPath $publishRoot) {
            throw "Generated documentation publication root could not be cleared before publishing the current version: $publishRoot. Architectural repair: release the file lock and rerun the build; never merge a new documentation version over stale generated output."
        }
        New-Item -ItemType Directory -Path $publishRoot -Force | Out-Null
        Copy-Item -Path (Join-Path $siteRoot "*") -Destination $publishRoot -Recurse -Force
        Remove-PublisherStudioStaleVersionedPdfs -Root $publishRoot -ExpectedPdfName $pdfName
        $publishedApiIndex = Join-Path $publishRoot "api\index.html"
        if (-not (Test-Path -LiteralPath $publishedApiIndex -PathType Leaf)) {
            throw "PublisherStudio documentation API entry point was not published: $publishedApiIndex"
        }
    }

    [xml]$xmlForCount = Get-Content -LiteralPath $polishedXmlPath -Raw -Encoding UTF8
    $xmlMemberCount = @($xmlForCount.SelectNodes("/doc/members/member")).Count
    $pdfPath = Join-Path $siteRoot $pdfName
    $pdfGenerated = $false
    if ($docfxBuildSucceeded -and $RequirePdf -and $documentationHtmlCacheReused -and
        (Test-Path -LiteralPath $documentationCachedPdfPath -PathType Leaf) -and
        (Test-PublisherStudioCompletePdf -Path $documentationCachedPdfPath -MinimumBytes $minimumCompletePdfBytes)) {
        $cachedPdfMode = [string]$documentationCacheManifestData.pdfMode
        $cachedPdfAccessibilityMode = [string]$documentationCacheManifestData.pdfAccessibilityMode
        if (-not [string]::IsNullOrWhiteSpace($cachedPdfMode) -and -not [string]::IsNullOrWhiteSpace($cachedPdfAccessibilityMode)) {
            Copy-Item -LiteralPath $documentationCachedPdfPath -Destination $pdfPath -Force
            $pdfGenerated = $true
            $pdfMode = $cachedPdfMode
            $pdfAccessibilityMode = $cachedPdfAccessibilityMode
            $pdfRenderer = [string]$documentationCacheManifestData.pdfRenderer
            $pdfSourcePageCount = [int]$documentationCacheManifestData.pdfSourcePageCount
            $pdfFileSize = (Get-Item -LiteralPath $pdfPath).Length
            $pdfBytesBeforeCompression = $pdfFileSize
            $pdfCompressionMode = "cached-validated-pdf"
            $pdfCompressionSavedBytes = 0
            $pdfGeneratedSourcePath = "durable-cache/$documentationCacheKey/$pdfName"
            $pdfCandidateCount = 1
            Write-Host "Reused validated cached PublisherStudio PDF ($pdfFileSize bytes); no browser/Playwright render was needed." -ForegroundColor Green
        }
    }

    if ($docfxBuildSucceeded -and $RequirePdf -and -not $pdfGenerated) {
        $sharedPdfLockStream = Enter-PublisherStudioSharedPdfLock
        Get-ChildItem -LiteralPath $siteRoot -Filter "*.pdf" -File -Recurse -ErrorAction SilentlyContinue |
            Remove-Item -Force -ErrorAction SilentlyContinue
        Remove-PublisherStudioTemporaryPath -Path $printBookRoot
        $pdfSourcePageCount = @(Get-PublisherStudioPrintPageFiles -SiteRoot $siteRoot).Count

        $requiresChunkedBrowserPdf = -not [string]::IsNullOrWhiteSpace($PackagingTool) -and $pdfSourcePageCount -gt $browserPdfChunkPages

        # Prefer the HTML browser path. Large release documentation is authoritative through adaptive browser chunks;
        # the DocFX PDF plug-in is retained only as a compatibility fallback for non-chunked, non-low-memory
        # documentation unless an operator explicitly accepts the monolithic fallback risk.
        if ($pdfSourcePageCount -gt 0) {
            $browserResult = $null
            try {
                $browser = Find-PublisherStudioDocumentationBrowser
                $initialBrowserPath = if ($null -ne $browser) { [string]$browser.Path } else { '' }
                if ($null -ne $browser) {
                    if ($requiresChunkedBrowserPdf) {
                        Write-Host "Printing $pdfSourcePageCount DocFX HTML pages in adaptive chunks of up to $browserPdfChunkPages pages with $($browser.Name); LocalGPT.ReleasePackaging will merge the chunks without a commercial PDF dependency." -ForegroundColor Cyan
                        # Keep content-addressed browser PDF chunks under the repository documentation
                        # storage, not beneath DocFX's already deep HTML payload cache. Chromium's
                        # native Windows PDF writer cannot reliably create files beyond MAX_PATH.
                        # The full documentation key preserves durable resume and cache isolation.
                        $browserChunkCacheRoot = Join-Path (Join-Path $buildStorage.Documentation 'PublisherStudio/p') $documentationCacheKey
                        Write-Host "Durable PublisherStudio PDF chunk cache: $browserChunkCacheRoot" -ForegroundColor DarkCyan
                        $browserResult = Invoke-PublisherStudioChunkedBrowserPdf -BrowserPath $browser.Path -SiteRoot $siteRoot -PdfPath $pdfPath -WorkingRoot $printBookRoot -PackagingTool $PackagingTool -TotalPageCount $pdfSourcePageCount -ChunkPages $browserPdfChunkPages -ChunkCacheRoot $browserChunkCacheRoot -MinimumBytes $minimumCompletePdfBytes
                        $pdfCandidateCount = if (Test-Path -LiteralPath $pdfPath -PathType Leaf) { 1 } else { 0 }
                        if ($browserResult.Succeeded) {
                            $pdfGenerated = Test-PublisherStudioCompletePdf -Path $pdfPath -MinimumBytes $minimumCompletePdfBytes
                            if ($pdfGenerated) {
                                $resolvedPdf = Get-Item -LiteralPath $pdfPath
                                $pdfFileSize = $resolvedPdf.Length
                                $pdfMode = "html-browser-chunked"
                                $pdfAccessibilityMode = [string]$browserResult.AccessibilityMode
                                $pdfRenderer = "$([string]$browser.Name) / adaptive chunks + PDFsharp merge"
                                $pdfGeneratedSourcePath = "adaptive-browser-chunks"
                            }
                        }
                    }
                    elseif ($pdfSourcePageCount -le $maximumBrowserPrintSourcePages) {
                        $pdfSourcePageCount = New-PublisherStudioHtmlPrintBook -SiteRoot $siteRoot -DestinationPath $printBookPath
                        Write-Host "Printing $pdfSourcePageCount DocFX HTML pages as one complete PublisherStudio PDF with $($browser.Name)." -ForegroundColor Cyan
                        $browserResult = Invoke-PublisherStudioBrowserPdf -BrowserPath $browser.Path -HtmlPath $printBookPath -PdfPath $pdfPath -WorkingRoot $printBookRoot -MinimumBytes $minimumCompletePdfBytes
                        $pdfCandidateCount = if (Test-Path -LiteralPath $pdfPath -PathType Leaf) { 1 } else { 0 }
                        if ($browserResult.Succeeded) {
                            $pdfGenerated = Test-PublisherStudioCompletePdf -Path $pdfPath -MinimumBytes $minimumCompletePdfBytes
                            if ($pdfGenerated) {
                                $resolvedPdf = Get-Item -LiteralPath $pdfPath
                                $pdfFileSize = $resolvedPdf.Length
                                $pdfMode = if ([string]$browserResult.RenderMode -eq "compatibility") { "html-browser-print-compatibility" } else { "html-browser-print" }
                                $pdfAccessibilityMode = [string]$browserResult.AccessibilityMode
                                $pdfRenderer = "$([string]$browser.Name) / $([string]$browserResult.RenderMode)"
                                $pdfGeneratedSourcePath = Get-PublisherStudioRelativePath -Root $docsRoot -Path $printBookPath
                            }
                        }
                    }
                    else {
                        $warnings.Add("The documentation has $pdfSourcePageCount printable pages and the managed release-packaging PDF merge helper is unavailable; skipping the unsafe giant browser print job.")
                    }

                    if (-not $pdfGenerated -and $null -ne $browserResult) {
                        $browserTail = @($browserResult.Diagnostics | Select-Object -Last 20) -join " | "
                        if ([string]::IsNullOrWhiteSpace($browserTail)) { $browserTail = "The browser returned no additional diagnostic." }
                        $warnings.Add("HTML browser PDF generation failed with exit code $($browserResult.ExitCode): $browserTail")
                    }
                }
                else {
                    $warnings.Add("Microsoft Edge, Google Chrome, or Chromium was not found for compact HTML-to-PDF printing.")
                }
            }
            catch {
                $warnings.Add("Complete DocFX HTML browser PDF generation failed: $($_.Exception.Message)")
            }
        }

        if (-not $pdfGenerated -and (($requiresChunkedBrowserPdf -and -not $monolithicPdfFallbackOverride) -or -not $allowMonolithicPdfFallback)) {
            $browserDiagnostics = @($warnings | Where-Object { $_ -match '(?i)browser|Edge|Chrome|Chromium' } | Select-Object -Last 8) -join ' | '
            if ([string]::IsNullOrWhiteSpace($browserDiagnostics)) { $browserDiagnostics = 'No browser diagnostic was captured.' }
            throw "PublisherStudio PDF rendering could not complete through the bounded browser path. The monolithic DocFX/Playwright fallback is disabled for chunked or low-memory documentation builds because it can exhaust memory and bypass durable chunk recovery. Set FUTURE2_DOCUMENTATION_ALLOW_MONOLITHIC_PDF_FALLBACK=1 only for an intentional operator override. Browser diagnostics: $browserDiagnostics"
        }

        if (-not $pdfGenerated) {
            Get-ChildItem -LiteralPath $siteRoot -Filter "*.pdf" -File -Recurse -ErrorAction SilentlyContinue |
                Remove-Item -Force -ErrorAction SilentlyContinue
            try {
                $nodeInfo = Resolve-PublisherStudioNode -AllowProvisioning -PreferCompatibleLts
                if ($null -ne $nodeInfo) {
                    $nodeVersionUsed = [string]$nodeInfo.Version
                    $nodeProvisioned = [bool]$nodeInfo.Provisioned
                    New-Item -ItemType Directory -Path $playwrightBrowserRoot -Force | Out-Null
                    $env:PLAYWRIGHT_NODEJS_PATH = [string]$nodeInfo.Path
                    $env:PLAYWRIGHT_BROWSERS_PATH = $playwrightBrowserRoot
                    $configuredPdfTimeout = 0
                    if ([int]::TryParse([string]$env:DOCFX_PDF_TIMEOUT, [ref]$configuredPdfTimeout) -and $configuredPdfTimeout -gt 0) {
                        $pdfTimeoutMilliseconds = $configuredPdfTimeout
                    }
                    else {
                        $env:DOCFX_PDF_TIMEOUT = [string]$pdfTimeoutMilliseconds
                    }
                    if ([string]::IsNullOrWhiteSpace($env:NODE_OPTIONS)) {
                        $env:NODE_OPTIONS = "--max-old-space-size=$documentationNodeHeapMb"
                    }
                    elseif ($env:NODE_OPTIONS -notmatch '(?i)--max-old-space-size(?:=|\s)') {
                        $env:NODE_OPTIONS = "$($env:NODE_OPTIONS) --max-old-space-size=$documentationNodeHeapMb"
                    }

                    if (-not (Ensure-PublisherStudioDocfxToolForPdfFallback)) {
                        throw "DocFX PDF fallback is unavailable because no runnable DocFX command could be resolved."
                    }
                    Write-Host "Generating the complete PDF with the DocFX PDF plug-in and Node.js $nodeVersionUsed. This can take several minutes for $pdfSourcePageCount pages; DocFX output is streamed live below." -ForegroundColor Cyan
                    $pdfResult = Invoke-PublisherStudioDocfx -Arguments @("pdf", $configPath, "--logLevel", "verbose")
                    $pdfCandidates = @(
                        Get-ChildItem -LiteralPath $siteRoot -Filter "*.pdf" -File -Recurse -ErrorAction SilentlyContinue |
                            Sort-Object @{ Expression = { if ($_.Name -eq $pdfName) { 0 } else { 1 } } },
                                @{ Expression = { $_.Length }; Descending = $true }
                    )
                    $pdfCandidateCount = $pdfCandidates.Count
                    if ($pdfResult.ExitCode -eq 0 -and $pdfCandidateCount -gt 0) {
                        $docfxPdf = $pdfCandidates | Where-Object { $_.Name -eq $pdfName } | Select-Object -First 1
                        if ($null -eq $docfxPdf) { $docfxPdf = $pdfCandidates | Select-Object -First 1 }
                        $pdfGeneratedSourcePath = Get-PublisherStudioRelativePath -Root $siteRoot -Path $docfxPdf.FullName
                        if (-not [string]::Equals($docfxPdf.FullName, $pdfPath, [StringComparison]::OrdinalIgnoreCase)) {
                            Copy-Item -LiteralPath $docfxPdf.FullName -Destination $pdfPath -Force
                        }
                        $pdfGenerated = Test-PublisherStudioCompletePdf -Path $pdfPath -MinimumBytes $minimumCompletePdfBytes
                        if ($pdfGenerated) {
                            $resolvedPdf = Get-Item -LiteralPath $pdfPath
                            $pdfFileSize = $resolvedPdf.Length
                            $pdfMode = "docfx-pdf-plugin"
                            $pdfAccessibilityMode = "html-accessibility-fallback"
                            $pdfRenderer = "DocFX PDF plug-in"
                        }
                    }

                    if (-not $pdfGenerated) {
                        $candidateSummary = @($pdfCandidates | ForEach-Object { "$(Get-PublisherStudioRelativePath -Root $siteRoot -Path $_.FullName)=$($_.Length)" }) -join ", "
                        $diagnosticTail = @($pdfResult.Output | Select-Object -Last 30) -join " | "
                        if ([string]::IsNullOrWhiteSpace($diagnosticTail)) { $diagnosticTail = "DocFX returned no PDF diagnostics." }
                        $warnings.Add("DocFX PDF plug-in exited with code $($pdfResult.ExitCode); candidates=[$candidateSummary]: $diagnosticTail")
                    }
                }
                else {
                    $warnings.Add("Node.js $minimumNodeMajor or later was unavailable for DocFX PDF generation.")
                }
            }
            catch {
                $warnings.Add("DocFX PDF plug-in failed: $($_.Exception.Message)")
            }
        }

        if ($pdfGenerated) {
            $pdfBytesBeforeCompression = (Get-Item -LiteralPath $pdfPath).Length
            $pdfFileSize = $pdfBytesBeforeCompression
            $shouldCompress = $pdfMode -eq "docfx-pdf-plugin" -or $pdfBytesBeforeCompression -ge $pdfCompressionTriggerBytes
            if ($shouldCompress) {
                $compression = Optimize-PublisherStudioPdf -Path $pdfPath -MinimumBytes $minimumCompletePdfBytes
                $pdfCompressionMode = [string]$compression.Mode
                $pdfBytesBeforeCompression = [long]$compression.BeforeBytes
                $pdfCompressionSavedBytes = [long]$compression.SavedBytes
                if ($compression.Applied) {
                    $pdfFileSize = [long]$compression.AfterBytes
                    if ($pdfMode -in @("html-browser-print", "html-browser-print-compatibility", "html-browser-chunked")) {
                        # Ghostscript rewrites the PDF. Keep HTML as the accessibility fallback instead of
                        # claiming that browser-native PDF tagging necessarily survived post-processing.
                        $pdfAccessibilityMode = "html-accessibility-fallback"
                    }
                    Write-Host "Compressed the documentation PDF from $pdfBytesBeforeCompression to $pdfFileSize bytes; vector text is retained and raster assets are screen-optimized." -ForegroundColor Green
                }
                elseif (-not [string]::IsNullOrWhiteSpace([string]$compression.Diagnostic)) {
                    $warnings.Add([string]$compression.Diagnostic)
                    $pdfFileSize = (Get-Item -LiteralPath $pdfPath).Length
                }
            }
            else {
                $pdfCompressionMode = "browser-native"
                $pdfCompressionSavedBytes = 0
            }
            if ($pdfFileSize -gt $maximumSanePdfBytes) {
                throw "Documentation PDF remained $pdfFileSize bytes after the compression stage, above the sane release limit of $maximumSanePdfBytes bytes. Refusing to publish a multi-gigabyte documentation payload."
            }
        }
    }
    # A durable cache entry can have been produced by an older build policy. Re-apply the
    # current size policy before trusting it so a historic multi-gigabyte DocFX PDF cannot
    # bypass compression simply because its HTML cache key still matches.
    if ($pdfGenerated -and $RequirePdf -and [string]::Equals($pdfCompressionMode, "cached-validated-pdf", [StringComparison]::Ordinal)) {
        $pdfFileSize = (Get-Item -LiteralPath $pdfPath).Length
        $pdfBytesBeforeCompression = $pdfFileSize
        if ($pdfFileSize -ge $pdfCompressionTriggerBytes) {
            $compression = Optimize-PublisherStudioPdf -Path $pdfPath -MinimumBytes $minimumCompletePdfBytes
            $pdfBytesBeforeCompression = [long]$compression.BeforeBytes
            $pdfCompressionSavedBytes = [long]$compression.SavedBytes
            if ($compression.Applied) {
                $pdfFileSize = [long]$compression.AfterBytes
                $pdfCompressionMode = "cached-$([string]$compression.Mode)"
                $pdfAccessibilityMode = "html-accessibility-fallback"
                Write-Host "Re-compressed the cached documentation PDF from $pdfBytesBeforeCompression to $pdfFileSize bytes under the current release policy." -ForegroundColor Green
            }
            else {
                $pdfCompressionMode = "cached-validated-pdf"
                if (-not [string]::IsNullOrWhiteSpace([string]$compression.Diagnostic)) { $warnings.Add([string]$compression.Diagnostic) }
                $pdfFileSize = (Get-Item -LiteralPath $pdfPath).Length
            }
        }
        if ($pdfFileSize -gt $maximumSanePdfBytes) {
            throw "Cached documentation PDF is $pdfFileSize bytes after the compression stage, above the sane release limit of $maximumSanePdfBytes bytes. Delete the stale cache entry or install Ghostscript; the build will not publish a giant handbook."
        }
    }

    if ($pdfGenerated -and $RequirePdf -and -not [string]::Equals($pdfCompressionMode, "cached-validated-pdf", [StringComparison]::Ordinal)) {
        Save-PublisherStudioDocumentationPdfCache `
            -CacheEntryRoot $documentationCacheEntryRoot `
            -PdfPath $pdfPath `
            -PdfName $pdfName `
            -PdfMode $pdfMode `
            -PdfAccessibilityMode $pdfAccessibilityMode `
            -PdfRenderer $pdfRenderer `
            -PdfSourcePageCount $pdfSourcePageCount `
            -PdfBytes $pdfFileSize
        Write-Host "Cached the validated PublisherStudio PDF beside the durable HTML cache." -ForegroundColor Green
    }

    if (-not $RequirePdf -and $docfxBuildSucceeded) {
        $warnings.Add("Complete PDF generation was explicitly disabled; this HTML-only diagnostic build does not emit a fallback PDF.")
    }

    if ($RequirePdf -and -not $pdfGenerated) {
        $pdfFailureDetails = @(
            $warnings |
                Where-Object { $_ -match '(?i)(DocFX HTML|print-book|browser PDF|Microsoft Edge|Google Chrome|Chromium|DocFX PDF|Node\.js|Playwright)' } |
                Select-Object -Last 6
        ) -join " | "
        if ([string]::IsNullOrWhiteSpace($pdfFailureDetails)) {
            $pdfFailureDetails = "No additional PDF diagnostic was emitted."
        }
        throw "Complete documentation PDF generation failed. $pdfFailureDetails"
    }
    $documentationCoreSucceeded = $true
}
finally {
    if ($null -ne $sharedDocumentationResourceLockStream) {
        $sharedDocumentationResourceLockStream.Dispose()
        $sharedDocumentationResourceLockStream = $null
    }
    if ($null -ne $sharedPdfLockStream) {
        $sharedPdfLockStream.Dispose()
        $sharedPdfLockStream = $null
    }
    # Release the per-product workspace lock immediately on a failed PDF/render stage. On success,
    # keep it until final status/publication validation is complete below.
    if (-not $documentationCoreSucceeded -and $null -ne $documentationLockStream) {
        $documentationLockStream.Dispose()
        $documentationLockStream = $null
    }
    Pop-Location
    if ($pdfLinkStubCreated) {
        Remove-Item -LiteralPath $pdfLinkStubPath -Force -ErrorAction SilentlyContinue
    }
    Remove-PublisherStudioTemporaryPath -Path $inputRoot
    Remove-PublisherStudioTemporaryPath -Path $documentationWorkRoot -Attempts 8 -DelayMilliseconds 250
    Remove-PublisherStudioTemporaryPath -Path $printBookRoot -Attempts 8 -DelayMilliseconds 250
    if (-not $documentationCoreSucceeded) {
        # A failed PDF stage must not strand a complete generated DocFX site in the repository.
        Remove-PublisherStudioTemporaryPath -Path $siteRoot -Attempts 8 -DelayMilliseconds 250
    }
}

# HTML-only Debug documentation intentionally has no standalone PDF. Keep the generated
# documentation self-consistent by disabling the handbook link instead of publishing a broken local link.
if (-not $pdfGenerated) {
    $escapedPdfName = [regex]::Escape($pdfName)
    foreach ($htmlFile in Get-ChildItem -LiteralPath $siteRoot -Filter "*.html" -File -Recurse -ErrorAction SilentlyContinue) {
        $htmlText = [IO.File]::ReadAllText($htmlFile.FullName)
        $updatedHtmlText = [regex]::Replace(
            $htmlText,
            '(?i)href=(?<quote>["''])(?:\.\./|\./)?' + $escapedPdfName + '\k<quote>',
            'href="#" aria-disabled="true" data-publisherstudio-pdf-unavailable="true" title="PDF handbook is unavailable only in this explicitly HTML-only diagnostic documentation build"')
        if (-not [string]::Equals($htmlText, $updatedHtmlText, [StringComparison]::Ordinal)) {
            [IO.File]::WriteAllText($htmlFile.FullName, $updatedHtmlText, [Text.UTF8Encoding]::new($false))
        }
    }
}

# GitHub Pages must serve the generated DocFX files verbatim rather than passing them through Jekyll.
$noJekyllPath = Join-Path $siteRoot ".nojekyll"
if (-not (Test-Path -LiteralPath $noJekyllPath -PathType Leaf)) {
    [IO.File]::WriteAllText($noJekyllPath, [string]::Empty, [Text.UTF8Encoding]::new($false))
}

foreach ($publishRoot in $publishRoots) {
    Remove-PublisherStudioTemporaryPath -Path $publishRoot -Attempts 8 -DelayMilliseconds 250
    if (Test-Path -LiteralPath $publishRoot) {
        throw "Generated documentation publication root could not be cleared before final publication: $publishRoot. Architectural repair: release the file lock and rerun the build; never merge a new documentation version over stale generated output."
    }
    New-Item -ItemType Directory -Path $publishRoot -Force | Out-Null
    foreach ($siteEntry in Get-ChildItem -LiteralPath $siteRoot -Force) {
        Copy-Item -LiteralPath $siteEntry.FullName -Destination (Join-Path $publishRoot $siteEntry.Name) -Recurse -Force
    }
    Remove-PublisherStudioStaleVersionedPdfs -Root $publishRoot -ExpectedPdfName $pdfName
    $status = [ordered]@{
        version = $Version
        generatedAtUtc = [DateTime]::UtcNow.ToString("O")
        htmlAvailable = Test-Path -LiteralPath (Join-Path $publishRoot "index.html")
        pdfAvailable = Test-Path -LiteralPath (Join-Path $publishRoot $pdfName)
        pdfFileName = $pdfName
        releasePdfFileName = $pdfName
        releasePdfBytes = $pdfFileSize
        runtimePdfPublished = Test-Path -LiteralPath (Join-Path $publishRoot $pdfName)
        xmlDocumentationFileName = "PublisherStudio.Web.xml"
        documentationMode = $documentationMode
        pdfMode = $pdfMode
        pdfAccessibilityMode = $pdfAccessibilityMode
        docfxVersion = "2.78.5"
        toolSource = $toolSource
        articleSourceCount = $articleSourceCount
        xmlMemberCount = $xmlMemberCount
        xmlCommentPolishCount = $xmlCommentPolishCount
        apiYamlCount = $apiYamlCount
        apiHtmlCount = $apiHtmlCount
        apiNavigationGroupCount = $apiNavigationGroupCount
        apiNamespacePageCount = $apiNamespacePageCount
        websiteThemeAssetCount = $websiteThemeAssetCount
        pdfBytes = $pdfFileSize
        pdfBytesBeforeCompression = $pdfBytesBeforeCompression
        pdfCompressionMode = $pdfCompressionMode
        pdfCompressionSavedBytes = $pdfCompressionSavedBytes
        pdfGeneratedSourcePath = $pdfGeneratedSourcePath
        pdfCandidateCount = $pdfCandidateCount
        pdfRenderer = $pdfRenderer
        pdfSourcePageCount = $pdfSourcePageCount
        minimumCompletePdfBytes = $minimumCompletePdfBytes
        nodeVersion = $nodeVersionUsed
        nodeProvisioned = $nodeProvisioned
        htmlPreflightValidated = $htmlPreflightValidated
        pdfTimeoutMilliseconds = $pdfTimeoutMilliseconds
        browserPdfTimeoutMilliseconds = $browserPdfTimeoutMilliseconds
        browserPdfPostRenderStabilityMilliseconds = $browserPdfPostRenderStabilityMilliseconds
        browserPdfChunkPages = $browserPdfChunkPages
        browserPdfChunkRetries = $browserPdfChunkRetries
        allowMonolithicPdfFallback = $allowMonolithicPdfFallback
        monolithicPdfFallbackOverride = $monolithicPdfFallbackOverride
        documentationSystemMemoryBytes = $documentationSystemMemoryBytes
        documentationSystemMemoryGiB = $documentationSystemMemoryGiB
        documentationLowMemoryMode = $documentationLowMemoryMode
        documentationSerializeHeavyStages = $documentationSerializeHeavyStages
        browserJavaScriptHeapMb = $browserJavaScriptHeapMb
        documentationNodeHeapMb = $documentationNodeHeapMb
        docfxBuildMaxParallelism = $docfxBuildMaxParallelism
        documentationCacheRoot = $documentationToolCacheRoot
        maximumSanePdfBytes = $maximumSanePdfBytes
        completeApiReference = $documentationMode -eq "docfx" -and $apiYamlCount -gt 1 -and $apiHtmlCount -gt 1
        warnings = @($warnings)
    }
    $statusPath = Join-Path $publishRoot "documentation-status.json"
    $status | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $statusPath -Encoding utf8

    $requiredArtifacts = [System.Collections.Generic.List[string]]::new()
    $requiredArtifacts.Add((Join-Path $publishRoot "index.html"))
    $requiredArtifacts.Add((Join-Path $publishRoot "PublisherStudio.Web.xml"))
    $requiredArtifacts.Add($statusPath)
    if ($documentationMode -eq "docfx") {
        $requiredArtifacts.Add((Join-Path $publishRoot "styles\publisherstudio-kawaii.css"))
        $requiredArtifacts.Add((Join-Path $publishRoot "styles\publisherstudio-kawaii.js"))
        $requiredArtifacts.Add((Join-Path $publishRoot "favicon.svg"))
        $requiredArtifacts.Add((Join-Path $publishRoot "favicon.ico"))
        $requiredArtifacts.Add((Join-Path $publishRoot "logo.svg"))
    }
    if ($RequirePdf -or $pdfGenerated) {
        $requiredArtifacts.Add((Join-Path $publishRoot $pdfName))
    }
    foreach ($requiredArtifact in $requiredArtifacts) {
        if (-not (Test-Path -LiteralPath $requiredArtifact -PathType Leaf)) {
            throw "Documentation generation did not produce the required artifact: $requiredArtifact"
        }
    }
    if ($documentationMode -eq "docfx") {
        $publishedIndex = Get-Content -LiteralPath (Join-Path $publishRoot "index.html") -Raw -Encoding UTF8
        foreach ($themeMarker in @("publisherstudio-kawaii-docs", "data-publisherstudio-theme-bootstrap", "data-publisherstudio-favicon", "data-publisherstudio-kawaii-style", "data-publisherstudio-kawaii-script")) {
            if ($publishedIndex -notmatch [regex]::Escape($themeMarker)) {
                throw "The generated DocFX home page is missing the required Kawaii theme marker: $themeMarker"
            }
        }
    }
}

# The source-tree/runtime documentation snapshot is also the embedded help payload. Normal builds
# require the complete versioned PDF. HTML-only output exists only as an explicit infrastructure
# diagnostic override, so keep this validation aligned with Directory.Build.targets on every platform.
if ($RequirePdf -or $pdfGenerated) {
    if (-not (Test-Path -LiteralPath $sourceWebRoot -PathType Container)) {
        throw "Runtime help-docs tree was not published: $sourceWebRoot"
    }
    $sourcePdfPath = Join-Path $sourceWebRoot $pdfName
    if (-not (Test-Path -LiteralPath $sourcePdfPath -PathType Leaf)) {
        throw "Embedded PublisherStudio documentation PDF was not published into the runtime help-docs tree: $sourcePdfPath"
    }
    $sourcePdfBytes = [long](Get-Item -LiteralPath $sourcePdfPath).Length
    if ($sourcePdfBytes -gt $maximumSanePdfBytes) {
        throw "Embedded PublisherStudio documentation PDF is $sourcePdfBytes bytes, above the configured sane-size ceiling of $maximumSanePdfBytes bytes."
    }
    $sourceStatusPath = Join-Path $sourceWebRoot 'documentation-status.json'
    if (Test-Path -LiteralPath $sourceStatusPath -PathType Leaf) {
        $sourceStatus = Get-Content -LiteralPath $sourceStatusPath -Raw | ConvertFrom-Json
        $sourceStatus | Add-Member -NotePropertyName releasePdfFileName -NotePropertyValue $pdfName -Force
        $sourceStatus | Add-Member -NotePropertyName releasePdfBytes -NotePropertyValue $sourcePdfBytes -Force
        $sourceStatus | Add-Member -NotePropertyName runtimePdfPublished -NotePropertyValue $true -Force
        $sourceStatus | Add-Member -NotePropertyName pdfAvailable -NotePropertyValue $true -Force
        $sourceStatus | Add-Member -NotePropertyName pdfBytes -NotePropertyValue $sourcePdfBytes -Force
        $sourceStatus | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $sourceStatusPath -Encoding utf8
    }
}
Remove-PublisherStudioTemporaryPath -Path $siteRoot -Attempts 8 -DelayMilliseconds 250

Write-Host "PublisherStudio documentation generated for version $Version using $documentationMode; PDF mode: $pdfMode." -ForegroundColor Green
if ($null -ne $documentationLockStream) {
    $documentationLockStream.Dispose()
    $documentationLockStream = $null
}
