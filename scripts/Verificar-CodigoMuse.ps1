#Requires -Version 7
# Revisar primero el contenido JS de las respuestas de edición.
param([Parameter(Mandatory)][string]$Work,[Parameter(Mandatory)][ValidateSet('qwen','glimmer')][string]$Model)
$ErrorActionPreference='Stop'
$dir=Join-Path (Resolve-Path $Work).Path $Model
foreach($answerFile in (Get-ChildItem -LiteralPath $dir -Filter 'edicion-*.json')) {
    $record=Get-Content -LiteralPath $answerFile.FullName -Raw | ConvertFrom-Json
    if(!$record.shape){Write-Output "$($answerFile.Name) sin array válido";continue}
    $code=($record.answer | ConvertFrom-Json -NoEnumerate)[5]
    if($code -isnot [string] -or !$code.TrimStart().StartsWith('function generationRate(')){throw 'Función inesperada'}
    $candidate=Join-Path $dir ($answerFile.BaseName+'.js')
    Set-Content -LiteralPath $candidate -Value $code -Encoding utf8NoBOM
    $result=& node (Join-Path $PSScriptRoot '../tests/muse-chat.cjs') $candidate velocidad
    if($LASTEXITCODE){throw 'El candidato no pudo ejecutarse'}
    $result|ConvertFrom-Json|Out-Null
    Set-Content -LiteralPath ($candidate+'.test') -Value $result
    Write-Output "$($answerFile.Name) $result"
}
