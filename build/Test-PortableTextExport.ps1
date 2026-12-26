$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '../src/PublisherStudio.Web/bin/Debug/net10.0')).Path
$runtime=dotnet --list-runtimes | Where-Object {$_ -like 'Microsoft.AspNetCore.App 10.0.*'} |Select-Object -Last 1
if($runtime -notmatch 'Microsoft.AspNetCore.App ([0-9.]+) \[([^\]]+)\]'){ throw 'Missing ASP.NET Core' }
[void][Reflection.Assembly]::LoadFrom((Join-Path $Matches[2] "$($Matches[1])/Microsoft.Extensions.Logging.Abstractions.dll"))
$shared=Join-Path $Matches[2] $Matches[1]
foreach($name in 'Microsoft.AspNetCore.Razor.Runtime','Microsoft.AspNetCore.Razor','Microsoft.AspNetCore.Mvc.Abstractions','Microsoft.AspNetCore.Mvc.Core','Microsoft.AspNetCore.Http.Abstractions','Microsoft.AspNetCore.Components','Microsoft.AspNetCore.Components.Web'){
    [void][Reflection.Assembly]::LoadFrom((Join-Path $shared ($name+'.dll')))
}
[void][Reflection.Assembly]::LoadFrom((Join-Path $root 'PublisherStudio.Web.dll'))
$log=[Microsoft.Extensions.Logging.Abstractions.NullLogger[PublisherStudio.Services.PublicationMarkupService]]::Instance
$service=[PublisherStudio.Services.PublicationMarkupService].GetConstructors()[0].Invoke([object[]]@($null,$log))
function Convert-StoryTestDocument([string]$xml){
    $memory=[IO.MemoryStream]::new()
    try {
        $archive=[IO.Compression.ZipArchive]::new($memory,[IO.Compression.ZipArchiveMode]::Create,$true)
        try {
            $entry=$archive.CreateEntry('word/document.xml').Open()
            try { $entry.Write([Text.Encoding]::UTF8.GetBytes($xml)) }finally{ $entry.Dispose() }
        }finally{ $archive.Dispose() }
        return ,$memory.ToArray()
    }finally{ $memory.Dispose() }
}
$doc=Convert-StoryTestDocument @'
<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>
<w:p><w:pPr><w:pStyle w:val="Heading2"/></w:pPr><w:r><w:t>Über 東京</w:t></w:r></w:p>
<w:p><w:r><w:rPr><w:b/></w:rPr><w:t>Bold</w:t></w:r><w:r><w:t> &lt;script&gt;[link] </w:t></w:r><w:r><w:rPr><w:i/></w:rPr><w:t>Italic</w:t></w:r>
<w:del><w:r><w:t>discard</w:t></w:r></w:del><w:r><w:rPr><w:vanish/></w:rPr><w:t>hidden</w:t></w:r></w:p>
<w:tbl><w:tr><w:tc><w:p><w:r><w:t>one|two</w:t></w:r></w:p></w:tc></w:tr></w:tbl>
</w:body></w:document>
'@
$before=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($doc))
$markdown=[Text.Encoding]::UTF8.GetString($service.ExportStoryText($doc,$false))
foreach($test in '## Über 東京','**Bold**','*Italic*','&lt;script&gt;','\[link\]','one\|two'){
    if(!$markdown.Contains($test)){throw "Missing $test in markdown"}
}
if($markdown -match 'discard|hidden|<script>'){throw 'Unexpected content'}
$data=[Text.Encoding]::UTF8.GetString($service.ExportStoryText($doc,$true)) |ConvertFrom-Json
if($data.blocks.Count -ne 3 -or $data.blocks[2].rows[0][0] -ne 'one|two' -or $data.blocks[0].heading -ne 2){ throw 'Story JSON' }
if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($doc)) -ne $before){throw 'Source mutation'}
$rows=[Collections.Generic.List[Collections.Generic.List[string]]]::new()
$rows.Add([string[]]@('Title','Notes'))
$rows.Add([string[]]@('A|B',"Ä$([char]10)🙂"))
1..40 | ForEach-Object {$rows.Add([string[]]@("row$_"))}
$table=[Text.Encoding]::UTF8.GetString($service.ExportTableText([string[]]@('X','Y'),$rows,$true,$false))
if(!$table.Contains('A\|B') -or !$table.Contains('Ä<br>🙂') -or !$table.Contains('row40') -or $table.Contains('Title')){ throw 'Markdown selection' }
$json=[Text.Encoding]::UTF8.GetString($service.ExportTableText([string[]]@('X','Y'),$rows,$false,$true))|ConvertFrom-Json
if($json.rows.Count -ne 42 -or $json.rows[0][0] -ne 'Title' -or $json.rows[41][1] -ne ''){throw 'JSON selection'}
$invalid=0
try{$null=$service.ExportTableText([string[]]@('same','Same'),$rows,$false,$false)}catch{$invalid++}
try{$null=$service.ExportStoryText((Convert-StoryTestDocument '<!DOCTYPE xml [<!ENTITY x "x">]><xml>&x;</xml>'),$false)}catch{$invalid++}
if($invalid -ne 2){throw 'Bad input accepted'}
Write-Output 'Story Markdown and JSON, selection Markdown and JSON, UTF-8, escaping, source integrity, 42 rows and invalid inputs passed.'

# Exercise the compiled editor registry through callbacks only. No server, publication or profile writes.
[void][Reflection.Assembly]::LoadFrom((Join-Path $shared 'Microsoft.Extensions.Options.dll'))
$sessionLog = [Microsoft.Extensions.Logging.Abstractions.NullLogger[PublisherStudio.Services.OrganicPlugins.PublisherEditorSessionRegistry]]::Instance
$options = [Microsoft.Extensions.Options.Options]::Create[PublisherStudio.BusinessObjects.OrganicPluginOptions]([PublisherStudio.BusinessObjects.OrganicPluginOptions]::new())
$registry = [PublisherStudio.Services.OrganicPlugins.PublisherEditorSessionRegistry]::new($options, $null, $sessionLog)
$script:targets = @{}
$script:deliveryCalls = 0
$describe = {
    param([guid]$id)
    [Threading.Tasks.Task]::FromResult[PublisherStudio.BusinessObjects.PublisherEditorSessionSnapshot]($script:targets[$id])
}
$create = {
    param($request)
    $script:deliveryCalls++
    $result = [PublisherStudio.BusinessObjects.PublisherDocumentCreateResult]@{ Success = $true }
    [Threading.Tasks.Task]::FromResult[PublisherStudio.BusinessObjects.PublisherDocumentCreateResult]($result)
}
function Register-DeliveryTestPage([guid]$publication, [guid]$page) {
    $id = $registry.Register($describe, $create, $null)
    $script:targets[$id] = [PublisherStudio.BusinessObjects.PublisherEditorSessionSnapshot]@{
        Id = $id
        CurrentPage = 1
        PublicationId = $publication
        CurrentPageId = $page
        Title = 'Identical title'
    }
    return $script:targets[$id]
}
function Assert-DeliveryTestRoute([string]$id, [guid]$expected) {
    $r = $registry.CreateAsync($id, $order, [Threading.CancellationToken]::None, $null).GetAwaiter().GetResult()
    if ($r.Success -ne ($expected -ne [guid]::Empty) -or ($r.Success -and $r.SessionId -ne $expected)) {
        throw 'Document delivery did not honor the selected page and session.'
    }
}
$sessions = foreach ($index in 1..10) { Register-DeliveryTestPage ([guid]::NewGuid()) ([guid]::NewGuid()) }
$chosen = $sessions[6]
$order = [PublisherStudio.BusinessObjects.PublisherDocumentCreateRequest]@{
    Kind = 'pdf'
    ExpectedPageId = $chosen.CurrentPageId
    ExpectedPublicationId = $chosen.PublicationId
    TargetPage = 1
}
Assert-DeliveryTestRoute '' ([guid]::Empty)
Assert-DeliveryTestRoute $chosen.Id $chosen.Id
$registry.Unregister($chosen.Id)
Assert-DeliveryTestRoute $chosen.Id ([guid]::Empty)
$reconnected = Register-DeliveryTestPage $chosen.PublicationId $chosen.CurrentPageId
Assert-DeliveryTestRoute $chosen.Id $reconnected.Id
$null = Register-DeliveryTestPage $chosen.PublicationId $chosen.CurrentPageId
Assert-DeliveryTestRoute $chosen.Id ([guid]::Empty)
if ($script:deliveryCalls -ne 2) { throw 'Unexpected document delivery callback count.' }
Write-Output 'Selected page, missing tab, unique reconnect and ambiguous reconnect passed with ten same-title sessions.'

$layoutLog = [Microsoft.Extensions.Logging.Abstractions.NullLogger[PublisherStudio.Services.Publication.PublicationElementLayoutService]]::Instance
$layout = [PublisherStudio.Services.Publication.PublicationElementLayoutService]::new($layoutLog)
$existing = [PublisherStudio.BusinessObjects.PublicationElement[]]@(
    [PublisherStudio.BusinessObjects.TextFrameElement]@{ X=21; Y=25; Width=165; Height=35; Visible=$true }
    [PublisherStudio.BusinessObjects.TextFrameElement]@{ X=20; Y=67; Width=170; Height=6; Visible=$true }
)
foreach ($width in 90,125) {
    $height = if ($width -eq 90) { 45 } else { 78 }
    $slot = $layout.FindAvailablePlacement($existing, $width, $height, 210, 297)
    if ($slot.Y -lt 73 -or $slot.Y + $height -gt 297 -or $slot.X -lt 0 -or $slot.X + $width -gt 210) {
        throw 'The incoming Story would cover the starter title or extend beyond the page.'
    }
}
Write-Output 'Both Story placements clear existing elements and page edges.'

# The layout engine returns a least-overlapping candidate on full pages. The insertion service must reject it.
$insertionType = [PublisherStudio.Services.OrganicPlugins.PublisherAiDocumentInsertionService]
$insertionLog = [Microsoft.Extensions.Logging.Abstractions.NullLogger[PublisherStudio.Services.OrganicPlugins.PublisherAiDocumentInsertionService]]::Instance
$insertion = $insertionType.GetConstructors()[0].Invoke([object[]]@($null,$null,$null,$null,$null,$null,$null,$layout,$insertionLog))
$freeSlot = $insertionType.GetMethod('FreeSlot', [Reflection.BindingFlags]'NonPublic,Instance')
$sheetPage = [PublisherStudio.BusinessObjects.PublicationPage]@{ WidthMm=210; HeightMm=297 }
$sheetPage.Elements.Add([PublisherStudio.BusinessObjects.TextFrameElement]@{ X=0; Y=0; Width=210; Height=297; Visible=$true })
foreach ($frame in @(@(125,78), @(90,45))) {
    $bounds = $freeSlot.Invoke($insertion, [object[]]@($sheetPage, [double]$frame[0], [double]$frame[1]))
    if ($null -ne $bounds) { throw 'A full page must trigger overflow instead of overlapping its content.' }
    $blank = [PublisherStudio.BusinessObjects.PublicationPage]@{ WidthMm=210; HeightMm=297 }
    $bounds = $freeSlot.Invoke($insertion, [object[]]@($blank, [double]$frame[0], [double]$frame[1]))
    if ($null -eq $bounds -or $sheetPage.Elements.Count -ne 1) { throw 'A clear page must fit without modifying the source.' }
    $blank.WidthMm = 40
    if ($null -ne $freeSlot.Invoke($insertion, [object[]]@($blank, [double]$frame[0], [double]$frame[1]))) {
        throw 'A clipped frame must never qualify as a free slot.'
    }
}
Write-Output 'Workbook and Story frames reject overlap and clipping and fit the fresh page.'

# Exercise the compiled editor parser without opening a publication or changing a user profile.
$pictures = [PublisherStudio.Services.PictureDocumentService]::new(
    [Microsoft.Extensions.Logging.Abstractions.NullLogger[PublisherStudio.Services.PictureDocumentService]]::Instance)
foreach ($mode in '"Multiply"', '"multiply"', '1', '99', '"bad"', 'null') {
    $payload = [Text.Json.JsonDocument]::Parse(('{"document":{"layers":[{"$type":"raster","blendMode":'+$mode+'}]}}'),[Text.Json.JsonDocumentOptions]::new())
    $valid = $mode -in '"Multiply"','1'
    try {
        $imported = $pictures.ReadImport($payload.RootElement)
        if (!$valid -or $imported.Document.Layers[0].BlendMode.ToString() -ne 'Multiply') { throw 'Incorrect blend mode acceptance.' }
    } catch {
        if ($valid -or $_.Exception.GetBaseException().GetType().Name -ne 'PictureImportException') { throw }
    } finally { $payload.Dispose() }
}
$preparation = [PublisherStudio.Services.PublicationPreparationService]::new($null, $options,
    [Microsoft.Extensions.Logging.Abstractions.NullLogger[PublisherStudio.Services.PublicationPreparationService]]::Instance)
$apply = $preparation.GetType().GetMethod('ApplyEdits', [Reflection.BindingFlags]'Instance,NonPublic')
$pageId = [guid]::NewGuid().ToString()
$elementId = [guid]::NewGuid().ToString()
$original = [Text.Json.JsonSerializer]::Deserialize[Text.Json.JsonElement](('{"pages":[{"id":"'+$pageId+'","elements":[{"id":"'+$elementId+'"}]}]}'),[Text.Json.JsonSerializerOptions]::Default)
$replacement = '{"pageId":"'+$pageId+'","elementId":"'+$elementId+'","element":{"$type":"text","name":"Edited"}}'
foreach ($body in $replacement, ('['+$replacement+']'), ('['+$replacement+','+$replacement+']'),
    $replacement.Replace($elementId, [guid]::NewGuid().ToString()), $replacement.Replace('"pageId"', '"absent"'), '[]', '{}') {
    $edits = [Text.Json.JsonDocument]::Parse($body, [Text.Json.JsonDocumentOptions]::new())
    $valid = $body -ceq $replacement -or $body -ceq ('['+$replacement+']')
    try {
        $draft = $apply.Invoke($preparation, @($original,$edits.RootElement)) | ConvertFrom-Json
        $item = $draft.pages[0].elements[0]
        if (!$valid -or $item.id -ne $elementId -or $item.name -cne 'Edited') { throw 'Unexpected publication replacement.' }
    } catch {
        if ($valid -or $_.Exception.GetBaseException().GetType().Name -ne 'PublicationInputException') { throw }
    } finally { $edits.Dispose() }
}
Write-Output 'Verified SVG blend modes and stable-ID publication corrections and rejections.'
