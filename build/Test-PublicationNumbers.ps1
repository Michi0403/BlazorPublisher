# Exercise the compiled publication parser directly. No application startup, user settings or database.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
$runtime = dotnet --list-runtimes | Where-Object { $_ -like 'Microsoft.AspNetCore.App 10.0.*' } | Select-Object -Last 1
if ($runtime -notmatch 'Microsoft.AspNetCore.App ([0-9.]+) \[([^\]]+)\]') { throw 'ASP.NET Core 10 is required.' }
$framework = Join-Path $Matches[2] $Matches[1]
foreach ($dll in (Get-ChildItem $framework -File -Filter 'Microsoft*.dll')) {
    if (![AppDomain]::CurrentDomain.GetAssemblies().GetName().Name.Contains($dll.BaseName)) {
        [void][Reflection.Assembly]::LoadFrom($dll.FullName)
    }
}
$assembly = [Reflection.Assembly]::LoadFrom((Join-Path $root 'src/PublisherStudio.Web/bin/Debug/net10.0/PublisherStudio.Web.dll'))
$type = $assembly.GetType('PublisherStudio.Services.PublicationDataService',$true)
$logger = [Microsoft.Extensions.Logging.Abstractions.NullLogger[object]].GetGenericTypeDefinition().MakeGenericType($type).GetField('Instance').GetValue($null)
$parser = [Activator]::CreateInstance($type,[object[]]@($null,$null,$null,$logger))
$previous = [Globalization.CultureInfo]::CurrentCulture
try {
    foreach ($culture in 'en-US','de-DE','fr-FR') {
        [Globalization.CultureInfo]::CurrentCulture = [Globalization.CultureInfo]::GetCultureInfo($culture)
        $sample = $parser.CreateSample('Quarterly Sales')
        $numbers = @($sample.Columns | Where-Object { $_.ValueKind -eq 'Number' } | ForEach-Object Name)
        if ($sample.Rows.Count -ne 8 -or ($numbers -join ',') -cne 'Revenue,Target' -or
            $sample.Columns[0].Name -cne 'Quarter' -or $sample.Columns[0].ValueKind -ne 'Text') {
            throw "$culture expected Quarter as text and Revenue,Target as measures. Found $($numbers -join ',')."
        }
        foreach ($label in 'Q1','Q4','Studio 542','2026-12-28','A1:B2') {
            $value = 0.0
            if ($parser.TryParseNumber($label,[ref]$value)) { throw "$culture parsed a label as a number." }
        }
        foreach ($case in @(@('4e2',400),@('25%',0.25),@('(70)',-70),@(([string][char]0x20ac + '858,882'),858882))) {
            $value = 0.0
            if (!$parser.TryParseNumber($case[0],[ref]$value) -or $value -ne $case[1]) { throw "$culture rejected $($case[0])." }
        }
    }
} finally {
    [Globalization.CultureInfo]::CurrentCulture = $previous
}
Write-Host 'Verified quarterly sales labels, measures, identifiers, currency, percentages and accounting values in three cultures.'
