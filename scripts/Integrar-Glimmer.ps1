#Requires -Version 7.4
param([Parameter(Mandatory)][string]$Aplicacion)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$archive = Join-Path $repo 'artifacts/glimmer-sm120a-4.zip'
if (!(Test-Path -LiteralPath $archive)) {
    Invoke-WebRequest 'https://github.com/RecknockT/Forja-50/releases/download/glimmer-sm120a-4/glimmer-sm120a-4.zip' -OutFile $archive
}
if ((Get-FileHash -LiteralPath $archive).Hash -ne '17cd976545af6b47804fcc9963577e8ab848a9d110964dddd3824a87ff9a9945') {
    throw 'Archivo de Glimmer incorrecto.'
}
$folder = Join-Path (Split-Path (Resolve-Path -LiteralPath $Aplicacion).Path -Parent) 'muse-optimized'
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$exe = Join-Path $folder 'muse.exe'
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try { [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('muse.exe'), $exe, $true) }
finally { $zip.Dispose() }
if ((Get-FileHash -LiteralPath $exe).Hash -ne '8aee9a2f0a4c9a7a2b06aec097673e873cad1347df5419d35b03dd672936998e') {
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
