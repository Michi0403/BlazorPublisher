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
