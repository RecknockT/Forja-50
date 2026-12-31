#Requires -Version 7.4
param([Parameter(Mandatory)][string]$Aplicacion)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$archive = Join-Path $repo 'artifacts/glimmer-sm120a-1.zip'
if (!(Test-Path -LiteralPath $archive)) {
    Invoke-WebRequest 'https://github.com/RecknockT/Forja-50/releases/download/glimmer-sm120a-1/glimmer-sm120a-1.zip' -OutFile $archive
}
if ((Get-FileHash -LiteralPath $archive).Hash -ne 'ba93c7ed8424cae154b940f32dbd082b48b32aca207b040df2ad2a406f5ea40f') {
    throw 'Archivo de Glimmer incorrecto.'
}
$folder = Join-Path (Split-Path (Resolve-Path -LiteralPath $Aplicacion).Path -Parent) 'muse-optimized'
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$exe = Join-Path $folder 'muse.exe'
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try { [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('muse.exe'), $exe, $true) }
finally { $zip.Dispose() }
if ((Get-FileHash -LiteralPath $exe).Hash -ne 'a198ec552a58ce249d646a7f1a715872fd24c0afba374ca24ee183bb73591b8e') {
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
