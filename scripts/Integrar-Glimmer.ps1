#Requires -Version 7.4
param([Parameter(Mandatory)][string]$Aplicacion)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$archive = Join-Path $repo 'artifacts/glimmer-sm120a-3.zip'
if (!(Test-Path -LiteralPath $archive)) {
    Invoke-WebRequest 'https://github.com/RecknockT/Forja-50/releases/download/glimmer-sm120a-3/glimmer-sm120a-3.zip' -OutFile $archive
}
if ((Get-FileHash -LiteralPath $archive).Hash -ne '5ce2aaeb5079c80e00001467fd912e3dac79e897e7bd486ade3606eec5d9b8fd') {
    throw 'Archivo de Glimmer incorrecto.'
}
$folder = Join-Path (Split-Path (Resolve-Path -LiteralPath $Aplicacion).Path -Parent) 'muse-optimized'
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$exe = Join-Path $folder 'muse.exe'
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try { [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('muse.exe'), $exe, $true) }
finally { $zip.Dispose() }
if ((Get-FileHash -LiteralPath $exe).Hash -ne '7782e942ae71c8fb7106b6fe5c4b8c416a2ea70a952ca6a63533b8d522a88c40') {
    throw 'El motor de Glimmer no coincide.'
}
foreach ($license in Get-ChildItem "$repo/licenses/glimmer" -File) {
    $target = Join-Path (Split-Path $folder) "licenses/glimmer/$($license.Name)"
    if ((Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath $license.FullName).Hash) {
        throw "Revisar $target."
    }
}
& $exe --help | Out-Null
if ($LASTEXITCODE) { throw "Error al abrir el motor de Glimmer." }
& "$PSScriptRoot/Verificar-Perfiles.ps1" -Aplicacion $Aplicacion
