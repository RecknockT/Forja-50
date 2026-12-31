#Requires -Version 5.1
param([Parameter(Mandatory=$true)][string]$Aplicacion)
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ('MiIALocal-profiles-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root -Force | Out-Null
$report = Join-Path $root 'result.json'
$process = Start-Process -FilePath $Aplicacion -ArgumentList '--data-root',('"'+$root+'"'),'--smoke-gpu-profiles',('"'+$report+'"') -WindowStyle Hidden -PassThru
if (!$process.WaitForExit(30000)) { $process.Kill(); throw 'La prueba de perfiles no terminó.' }
if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $report)) { throw 'Falta el resultado de perfiles.' }
$result = Get-Content -LiteralPath $report -Raw | ConvertFrom-Json
if ($result.status -ne 'PASS' -or $result.profiles -ne 4 -or !$result.excludedLaptop -or $result.gpuStarted) { throw "Fallaron los perfiles: $($result | ConvertTo-Json -Compress)" }
Write-Output 'PASS perfiles simulados de RTX 5080, 5070 Ti, 4080 y 3090, selector avanzado y exclusión de Laptop'
