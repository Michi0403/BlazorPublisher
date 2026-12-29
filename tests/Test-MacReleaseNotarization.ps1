Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
foreach ($file in @('Build-Release.ps1', 'build/NativeReleasePackaging.ps1')) {
    $tokens = $null
    $errors = $null
    $ast = [Management.Automation.Language.Parser]::ParseFile((Join-Path $root $file), [ref]$tokens, [ref]$errors)
    if ($errors) { throw ($errors | Out-String) }
    # Load the production functions without starting a build or contacting Apple.
    $functions = $ast.FindAll({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] }, $false)
    . ([scriptblock]::Create(($functions.Extent.Text -join "`n")))
}

function Assert-Equal($Expected, $Actual) {
    if ($Expected -cne $Actual) { throw "Expected [$Expected], got [$Actual]." }
}

$FinalizeMacArtifact = 'dmg'
$calls = [Collections.Generic.List[string]]::new()
$statuses = [Collections.Generic.Queue[string]]::new()
@('timeout', '', 'In Progress', 'Accepted', 'Invalid') | ForEach-Object { $statuses.Enqueue($_) }
function Get-ExternalCommandPath($Name) { return 'xcrun' }
function Get-MacNotaryArguments { return @('--keychain-profile', 'fixture') }
function Get-EnvironmentText($Name) { return $null }
function Start-Sleep {
    param($Seconds)
    if ($calls.Count -gt 8) { throw 'Notarization did not reach a decision within the fixture calls.' }
}
function Invoke-MacNotaryToolOnce($Operation, $Arguments) {
    $command = $Arguments[0]
    $calls.Add($command)
    switch ($command) {
        history {
            $entries = @()
            # Apple publishes the submission only on the second reconciliation query.
            if ($calls.Count -ge 4) {
                $entries = @(@{ id = 'test-id'; name = 'sample.dmg'; createdDate = [DateTime]::UtcNow.ToString('O'); status = 'In Progress' })
            }
            return [pscustomobject]@{ ExitCode = 0; Output = @((@{history = $entries} | ConvertTo-Json -Compress)); Details = '' }
        }
        submit { return [pscustomobject]@{ ExitCode = 1; Output = @(); Details = 'Ambiguous upload response' } }
        info {
            $value = $statuses.Dequeue()
            if ($value -eq 'timeout') { return [pscustomobject]@{ ExitCode = 124; Output = @(); Details = 'Simulated query timeout' } }
            return [pscustomobject]@{ ExitCode = 0; Output = @((@{status = $value} | ConvertTo-Json -Compress)); Details = '' }
        }
        log {
            Set-Content -LiteralPath $Arguments[-1] -Value '{"status":"Invalid"}'
            return [pscustomobject]@{ ExitCode = 0; Output = @(); Details = '' }
        }
        default { throw "Unexpected notarytool call $command." }
    }
}

$fixtureDirectory = Join-Path ([IO.Path]::GetTempPath()) ('publisher-notary-fixture-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $fixtureDirectory | Out-Null
try {
    $artifact = Join-Path $fixtureDirectory 'sample.dmg'
    Set-Content -LiteralPath $artifact -Value 'Package bytes'
    Assert-Equal 'test-id' (Ensure-MacNotarySubmissionAccepted $artifact)
    Assert-Equal 'accepted' (Get-MacNotaryState $artifact).phase
    Assert-Equal 'history submit history history info info info info' ($calls -join ' ')

    $rejection = ''
    try { Ensure-MacNotarySubmissionAccepted $artifact }
    catch { $rejection = $_.Exception.Message }
    Assert-Equal $true ($rejection.Contains("terminal status 'Invalid'"))
    Assert-Equal $true (Test-Path -LiteralPath "$artifact.notary-log.json")
    Assert-Equal 1 @($calls | Where-Object { $_ -eq 'submit' }).Count
}
finally { Remove-Item -LiteralPath $fixtureDirectory -Recurse -Force }

$events = [Collections.Generic.List[string]]::new()
$summary = ''
try {
    Invoke-MacCoordinatedReleaseWork -Runtimes @('osx-x64', 'win-x64', 'osx-arm64') -Publish {
        param($rid)
        $events.Add("package-$rid")
        if ($rid -eq 'win-x64') { throw 'Simulated Windows packaging failure' }
    } -Finalize {
        param($rid, $kind)
        $events.Add("finalize-$rid-$kind")
        if ($rid -eq 'osx-x64' -and $kind -eq 'dmg') { throw 'Simulated Apple rejection' }
    }
}
catch { $summary = $_.Exception.Message }
Assert-Equal 'package-osx-x64 package-win-x64 package-osx-arm64 finalize-osx-x64-dmg finalize-osx-x64-pkg finalize-osx-arm64-dmg finalize-osx-arm64-pkg' ($events -join ' ')
Assert-Equal $true ($summary.Contains('Simulated Windows packaging failure') -and $summary.Contains('Simulated Apple rejection'))

$appVersion = '5.0.6'
$Configuration = 'Release'
$WireProtocolVersion = '2.1.1'
$wireIdentity = @{ Sha256 = 'a' * 64 }
$IncludeArchPackage = $IncludeFlatpak = $false
$ReleasePackagingVersion = '1.1.2'
$ForceRebuildArtifacts = $RefreshWireProtocolPackage = $RefreshReleasePackagingPackage = $false
$UseBundledWireProtocolPackage = $UseContainerPackaging = $ProvisionNativePackagingTools = $RequireOptionalNativePackages = $false
$script:releaseSourceFingerprint = 'fixture-source'
$artifacts = Join-Path ([IO.Path]::GetTempPath()) ('publisher-resume-fixture-' + [Guid]::NewGuid().ToString('N'))
$script:runtimeResumeDirectory = Join-Path $artifacts ".runtime-resume-$appVersion"
try {
    $setupDirectory = Join-Path $artifacts "staging/$appVersion/win-x64/setup"
    New-Item -ItemType Directory -Path $setupDirectory -Force | Out-Null
    Set-Content -LiteralPath (Join-Path $setupDirectory 'PublisherStudio.Setup.exe') -Value 'Standalone installer'
    $paths = @(foreach ($name in @('winx64.zip','setupwinx64.zip')) {
        $path = Join-Path $artifacts $name
        Set-Content -LiteralPath $path -Value $name
        $path
    })
    Save-ResumableRuntimeFiles -Rid 'win-x64' -Paths $paths
    Remove-Item -LiteralPath (Join-Path $artifacts 'staging') -Recurse -Force
    Assert-Equal ($paths -join '|') (@(Get-ResumableRuntimeFiles 'win-x64') -join '|')

    $wireIdentity.Sha256 = 'b' * 64
    Assert-Equal 0 @(Get-ResumableRuntimeFiles 'win-x64').Count
    $wireIdentity.Sha256 = 'a' * 64
    Assert-Equal ($paths -join '|') (@(Get-ResumableRuntimeFiles 'win-x64') -join '|')

    $cachedInstaller = Join-Path $script:runtimeResumeDirectory 'PublisherStudio.Setup.exe'
    Set-Content -LiteralPath $cachedInstaller -Value 'Changed installer'
    Assert-Equal 0 @(Get-ResumableRuntimeFiles 'win-x64').Count
}
finally { Remove-Item -LiteralPath $artifacts -Recurse -Force }

Write-Host 'Sequential macOS notarization regression checks passed.'
