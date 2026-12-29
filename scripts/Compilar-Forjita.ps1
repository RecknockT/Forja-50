#Requires -Version 5.1
param([string]$Gromi = (Join-Path $PSScriptRoot '..\..\Gromi'), [switch]$Pruebas, [switch]$ObtenerSdk)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$revision = '4610e892055b8299650ca50e7113e31d7bfa56c1'
$artifacts = Join-Path $root 'artifacts'
$sdk = Join-Path $artifacts 'gromi-sdk'
$archive = Join-Path $artifacts 'gromi-sdk.tar'
New-Item -ItemType Directory -Path $sdk -Force | Out-Null
if ($ObtenerSdk) {
    $Gromi = Join-Path $artifacts 'gromi-source.git'
    git init --bare $Gromi
    if ($LASTEXITCODE) { throw 'No se pudo preparar el repositorio del SDK.' }
    git -C $Gromi fetch --no-tags --depth=1 https://github.com/ssotomayor/gromi.git $revision
    if ($LASTEXITCODE) { throw 'No se pudo obtener la revision fijada de Gromi.' }
}
git -C $Gromi archive --format=tar --output=$archive $revision
if ($LASTEXITCODE) { throw "Falta la revision $revision en el repositorio de Gromi." }
tar -xf $archive -C $sdk --exclude=.agents --exclude=.claude --exclude=client/.agents
if ($LASTEXITCODE) { throw 'No se pudo extraer el SDK.' }
$oldSkip = $env:LIVEKIT_BUNDLE_SKIP
Push-Location (Join-Path $root 'src\Forjita')
try {
    if ($Pruebas) {
        $env:LIVEKIT_BUNDLE_SKIP = '1'
        cargo test --locked
        if ($LASTEXITCODE) { throw 'Fallaron las pruebas del conector.' }
    }
    cargo build --locked --release
    if ($LASTEXITCODE) { throw 'Fallo la compilacion del conector.' }
} finally {
    $env:LIVEKIT_BUNDLE_SKIP = $oldSkip
    Pop-Location
}
