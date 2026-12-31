#Requires -Version 7
# Revisar antes las funciones y los diffs generados en las dos copias aisladas.
param([Parameter(Mandatory)][string]$Work,[Parameter(Mandatory)][ValidateSet('qwen','glimmer')][string]$Model)
$ErrorActionPreference = 'Stop'
$dir = Join-Path (Resolve-Path $Work).Path $Model
foreach ($case in 'historial','velocidad') {
    $record = Get-Content -LiteralPath "$dir/$case.json" -Raw | ConvertFrom-Json
    if (!$record.changed) { Write-Output "$case sin cambios"; continue }
    $file = "$dir/$case/src/MiIALocal.Desktop/Workspace/Chat.js"
    $sha = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    $result = & node (Join-Path $PSScriptRoot '../tests/muse-chat.cjs') $file $case
    if ($LASTEXITCODE) { throw "No se pudo validar $case" }
    $test = $result | ConvertFrom-Json
    $test | Add-Member -NotePropertyName sha -NotePropertyValue $sha
    $test | ConvertTo-Json -Compress | Set-Content -LiteralPath "$dir/$case.test" -Encoding utf8NoBOM
    Write-Output "$case $result"
}
