#Requires -Version 5.1
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$env:DOTNET_ROOT_X64 = Join-Path $projectRoot '.tools\dotnet'
$application = Join-Path $projectRoot 'src\MiIALocal.Desktop\bin\dev\Release\net10.0-windows\Forja 50.exe'
if (!(Test-Path -LiteralPath $application)) { throw 'Ejecutá scripts\Compilar.ps1 antes de abrir la aplicación.' }
$dataDirectory = Join-Path $projectRoot '.dev-data'
Start-Process -FilePath $application -ArgumentList @('--data-root', ('"' + $dataDirectory + '"')) -WindowStyle Hidden
