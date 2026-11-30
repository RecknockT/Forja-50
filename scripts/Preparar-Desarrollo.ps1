#Requires -Version 5.1
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$sdk = (Get-Content -LiteralPath (Join-Path $projectRoot 'global.json') -Raw | ConvertFrom-Json).sdk
$toolsDirectory = Join-Path $projectRoot '.tools'
New-Item -ItemType Directory -Path $toolsDirectory -Force | Out-Null
$installer = Join-Path $toolsDirectory 'dotnet-install.ps1'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
Invoke-WebRequest -Uri 'https://dot.net/v1/dotnet-install.ps1' -OutFile $installer -UseBasicParsing
& $installer -Version $sdk.version -InstallDir (Join-Path $toolsDirectory 'dotnet') -NoPath
$dotnetExe = Join-Path $toolsDirectory 'dotnet\dotnet.exe'
if (!(Test-Path -LiteralPath $dotnetExe)) { throw 'No se encontro el SDK local despues de instalar.' }
$installedSdks = & $dotnetExe --list-sdks
if ($LASTEXITCODE -ne 0 -or !(@($installedSdks) -match "^$([regex]::Escape($sdk.version)) ")) {
    throw "No se pudo verificar el SDK local $($sdk.version)."
}
Write-Output 'SDK preparado dentro del proyecto. Ejecutá scripts\Compilar.ps1.'
