Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReleaseSourceFingerprint.Common.ps1')

$fixture = Join-Path ([IO.Path]::GetTempPath()) ('PublisherStudioReleaseFingerprint-' + [guid]::NewGuid().ToString('N'))
$outputs = @(
    'docs/architecture/.DS_Store'
    'docs/architecture/._diagram.md'
    'docs/input/generated.md'
    'docs/api/LocalGPT.yml'
    'docs/_site/article.html'
    'docs/.tools/browser'
    'docs/.print-book/render/browser-chunks/front-matter.html'
    'docs/PublisherStudio-5.0.2.pdf'
    'src/PublisherStudio.Web/wwwroot/help-docs/index.html'
    'src/PublisherStudio.Web/obj/build.asset'
    'src/PublisherStudio.Web/node_modules/.bin/devextreme-bundler'
    'src/PublisherStudio.Web/node_modules/devextreme/package.json'
    '.github/pages/publisherstudio-docs.zip'
    'artifacts/release/PublisherStudio.zip'
)
$source = Join-Path $fixture 'docs/architecture/diagram.md'
$packageLock = Join-Path $fixture 'src/PublisherStudio.Web/package-lock.json'
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($source))
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($packageLock))
try {
    [IO.File]::WriteAllText($source, 'Authored documentation')
    [IO.File]::WriteAllText($packageLock, '{}')
    $expected = Get-ReleaseSourceFingerprint -RepositoryRoot $fixture
    foreach ($relative in $outputs) {
        $file = Join-Path $fixture $relative
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
        [IO.File]::WriteAllText($file, 'Generated build output')
    }
    $chunk = Join-Path $fixture 'docs/.print-book/render/browser-chunks/front-matter.html'
    $openChunk = [IO.File]::Open($chunk, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    try {
        if ((Get-ReleaseSourceFingerprint -RepositoryRoot $fixture) -cne $expected) {
            throw 'Generated build output changed the release source fingerprint.'
        }
    }
    finally {
        $openChunk.Dispose()
    }
    Remove-Item -LiteralPath $chunk
    if ((Get-ReleaseSourceFingerprint -RepositoryRoot $fixture) -cne $expected) {
        throw 'Removal of a rendered documentation chunk changed the release source fingerprint.'
    }
    [IO.File]::WriteAllText($packageLock, '{"lockfileVersion":3}')
    if ((Get-ReleaseSourceFingerprint -RepositoryRoot $fixture) -ceq $expected) {
        throw 'A package-lock change did not invalidate the release source fingerprint.'
    }
    [IO.File]::WriteAllText($packageLock, '{}')
    [IO.File]::AppendAllText($source, ' changed')
    if ((Get-ReleaseSourceFingerprint -RepositoryRoot $fixture) -ceq $expected) {
        throw 'An authored documentation change did not invalidate the release source fingerprint.'
    }
}
finally {
    Remove-Item -LiteralPath $fixture -Recurse -Force
}
Write-Host 'Release source fingerprint passed generated-output exclusion and authored-source change checks.' -ForegroundColor Green
