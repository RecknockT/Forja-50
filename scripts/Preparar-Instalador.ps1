#Requires -Version 5.1
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$toolsDirectory = Join-Path $projectRoot '.tools'
$destination = Join-Path $toolsDirectory 'inno-7.1.1'
if (Test-Path -LiteralPath (Join-Path $destination 'ISCC.exe')) { return }
New-Item -ItemType Directory -Path $toolsDirectory -Force | Out-Null
$download = Join-Path $toolsDirectory 'innosetup-7.1.1-x64.exe'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
Invoke-WebRequest -Uri 'https://github.com/jrsoftware/issrc/releases/download/is-7_1_1/innosetup-7.1.1-x64.exe' -OutFile $download -UseBasicParsing
if ((Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash -ne '8A5A6711C3766A6E5FB74F280BA0E3551E719CE94538D901FDBD1F8F9920B3F0') { throw 'El SHA-256 del compilador no coincide con la version verificada.' }
$signature = Get-AuthenticodeSignature -LiteralPath $download
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'Pyrsys') { throw 'La firma del compilador oficial no es valida.' }
$process = Start-Process -FilePath $download -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/SP-','/CURRENTUSER','/NOICONS','/TASKS=""',('/DIR="'+$destination+'"')) -WindowStyle Hidden -PassThru
$process.WaitForExit()
if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath (Join-Path $destination 'ISCC.exe'))) { throw 'No se pudo preparar Inno Setup.' }
Write-Output 'Compilador de instaladores preparado dentro de .tools.'
