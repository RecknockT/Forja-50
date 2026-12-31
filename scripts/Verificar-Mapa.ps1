#Requires -Version 7
# Comprueba navegación local sin abrir enlaces externos ni ejecutar los ensayos.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$docs = Join-Path $root 'docs'
$links = 0
$indexed = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($page in 'AGENTS.md','CLAUDE.md','README.md','docs/MAP.md') {
    $path = Join-Path $root $page
    $base = Split-Path $path
    $content = Get-Content -LiteralPath $path -Raw
    foreach ($match in [regex]::Matches($content, '\]\(([^)]+)\)')) {
        $target = $match.Groups[1].Value.Split('#')[0]
        if (!$target -or $target -match '^(https?://|mailto:)') { continue }
        $destination = [IO.Path]::GetFullPath([Uri]::UnescapeDataString($target), $base)
        if (!(Test-Path -LiteralPath $destination)) { throw "Enlace roto en $page hacia $target" }
        if ($page -eq 'docs/MAP.md') { [void]$indexed.Add($destination) }
        $links++
    }
}
$reports = Get-ChildItem -LiteralPath $docs -File -Recurse | Where-Object {
    $_.Extension -in '.md','.csv' -and $_.FullName -ne (Join-Path $docs 'MAP.md')
}
foreach ($report in $reports) {
    if (!$indexed.Contains($report.FullName)) { throw "Falta en docs/MAP.md el archivo $($report.Name)" }
}
Write-Output "$links enlaces locales verificados y $($reports.Count) documentos y CSV indexados."
