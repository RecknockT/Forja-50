#Requires -Version 7.4
param([Parameter(Mandatory)][string]$Aplicacion)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$archive = Join-Path $repo 'artifacts/glimmer-sm120a-2.zip'
if (!(Test-Path -LiteralPath $archive)) {
    Invoke-WebRequest 'https://github.com/RecknockT/Forja-50/releases/download/glimmer-sm120a-2/glimmer-sm120a-2.zip' -OutFile $archive
}
if ((Get-FileHash -LiteralPath $archive).Hash -ne 'b6ff7585e8dc09393a6ea3e474963fd7c6b17f6ef68c65caa83aff3ebbd54e9b') {
    throw 'Archivo de Glimmer incorrecto.'
}
$folder = Join-Path (Split-Path (Resolve-Path -LiteralPath $Aplicacion).Path -Parent) 'muse-optimized'
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$exe = Join-Path $folder 'muse.exe'
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try { [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('muse.exe'), $exe, $true) }
finally { $zip.Dispose() }
if ((Get-FileHash -LiteralPath $exe).Hash -ne 'f6c5440751ac511bcc118535dfe906d78616c48eeb73e2ae85183e7c2d0ae7fa') {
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
