[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$programPath = Join-Path $root 'src/PublisherStudio.InstallerConsole/Program.cs'
$nativePath = Join-Path $root 'build/NativeReleasePackaging.ps1'
$program = Get-Content -LiteralPath $programPath -Raw
$native = Get-Content -LiteralPath $nativePath -Raw

function Assert-StartupContract([string]$Path, [string]$Source, [string]$Start, [string]$End, [string[]]$Required, [string[]]$Forbidden) {
    $startIndex = $Source.IndexOf($Start, [StringComparison]::Ordinal)
    $endIndex = $Source.IndexOf($End, [Math]::Max(0, $startIndex), [StringComparison]::Ordinal)
    if ($startIndex -lt 0 -or $endIndex -le $startIndex) {
        throw "$Path(1,1): error PSINSTALL02: Could not locate the installed runtime ownership check beginning with '$Start'."
    }
    $body = $Source.Substring($startIndex, $endIndex - $startIndex)
    $line = ($Source.Substring(0, $startIndex).Split([char]10)).Count
    foreach ($check in $Required) {
        if (-not $body.Contains($check)) {
            throw "$Path($line,1): error PSINSTALL02: Installed startup must verify the runtime owner before using its endpoint. Missing '$check'."
        }
    }
    foreach ($check in $Forbidden) {
        if ($body.Contains($check)) {
            throw "$Path($line,1): error PSINSTALL02: Installed startup cannot treat an unowned listener as ready. Found '$check'."
        }
    }
}

Assert-StartupContract $programPath $program 'private static void StartPublisherStudio(' 'private static bool TryGetRunningEndpoint(' @(
    'TryGetRunningEndpoint("PublisherStudio", "PublisherStudio", exePath',
    'UseShellExecute = true',
    'WaitForRuntimeEndpoint('
) @('CreateNoWindow = true', 'ProcessWindowStyle.Hidden')

Assert-StartupContract $programPath $program 'private static bool TryGetRunningEndpoint(' 'private static string WaitForRuntimeEndpoint(' @(
    '!PathsEqual(executableElement.GetString(), expectedExecutablePath)',
    '!PathsEqual(process.MainModule?.FileName, expectedExecutablePath)',
    'recordedAt.UtcDateTime < process.StartTime.ToUniversalTime()',
    'versionElement.GetString() != installedVersion'
) @()

Assert-StartupContract $programPath $program 'private static string WaitForRuntimeEndpoint(' 'private static void OpenDefaultBrowser(' @(
    'endpointProcessId != process.Id',
    'recordedAt.UtcDateTime < process.StartTime.ToUniversalTime()'
) @()

Assert-StartupContract $nativePath $native 'is_packaged_process() {' 'endpoint_responds() {' @(
    'case "$owner_command" in "$BIN"|"$BIN "*)',
    '[ "$owner_pid" != "$expected_pid" ]',
    '[ "$endpoint_executable" = "$BIN" ] && [ "$endpoint_version" = "$EXPECTED_VERSION" ] || continue',
    'is_packaged_process "$owner_pid" || continue'
) @()

Assert-StartupContract $nativePath $native '"$BIN" >>"$LOG_FILE" 2>&1 &' 'function Remove-NonTargetMacRuntimeAssets' @(
    'read_endpoint "$pid"'
) @('FALLBACK_URL', 'endpoint_responds "http://')

Write-Host 'PublisherStudio installed runtime ownership gate passed.'
