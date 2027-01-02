#Requires -Version 5.1
param([switch]$Publicar, [string]$CompiladorInstalador)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$env:DOTNET_ROOT_X64 = Join-Path $projectRoot '.tools\dotnet'
$version = [regex]::Match([IO.File]::ReadAllText((Join-Path $projectRoot 'src\MiIALocal.Core\Configuration.cs')), 'public const string Version = "([^"]+)"').Groups[1].Value
if ($version -notmatch '^\d+\.\d+\.\d+(-[a-zA-Z0-9.-]+)?$') { throw 'La version del producto no es valida.' }
$dotnetExe = Join-Path $projectRoot '.tools\dotnet\dotnet.exe'
if (!(Test-Path -LiteralPath $dotnetExe)) {
    throw 'Falta el SDK local de .NET. Ejecutá primero scripts\Preparar-Desarrollo.ps1.'
}
$env:DOTNET_CLI_HOME = Join-Path $projectRoot '.tools\dotnet-home'
$env:NUGET_PACKAGES = Join-Path $projectRoot '.tools\nuget'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
& $dotnetExe build (Join-Path $projectRoot 'MiIALocal.slnx') -c Release --nologo -p:ForjaDevelopment=true
if ($LASTEXITCODE -ne 0) { throw 'La compilación falló.' }
& $dotnetExe run --project (Join-Path $projectRoot 'tests\MiIALocal.Tests') -c Release --no-build
if ($LASTEXITCODE -ne 0) { throw 'Las pruebas fallaron.' }
if ($env:FORJA_TEST_PYTHON) {
    & $env:FORJA_TEST_PYTHON (Join-Path $projectRoot 'tests/visual_bridge_test.py')
    if ($LASTEXITCODE -ne 0) { throw 'Falló la prueba del puente visual.' }
    & $env:FORJA_TEST_PYTHON (Join-Path $projectRoot 'tests/wan_stage_test.py')
    if ($LASTEXITCODE -ne 0) { throw 'Falló la prueba de etapas Wan.' }
}
$developmentApp = Join-Path $projectRoot 'src\MiIALocal.Desktop\bin\dev\Release\net10.0-windows\Forja 50.exe'
& (Join-Path $PSScriptRoot 'Verificar-Cierre.ps1') -Aplicacion $developmentApp
& (Join-Path $PSScriptRoot 'Verificar-Configuracion.ps1') -Aplicacion $developmentApp
& (Join-Path $PSScriptRoot 'Verificar-Perfiles.ps1') -Aplicacion $developmentApp
& (Join-Path $PSScriptRoot 'Verificar-Modos.ps1') -Aplicacion $developmentApp
& (Join-Path $PSScriptRoot 'Verificar-CuentaYLimpieza.ps1') -Aplicacion $developmentApp
& (Join-Path $PSScriptRoot 'Verificar-Almacenamiento.ps1') -Aplicacion $developmentApp
if (!$Publicar) { return }
if ($CompiladorInstalador) {
    & (Join-Path $PSScriptRoot 'Verificar-Instalador.ps1') -Compilador $CompiladorInstalador
}
$output = Join-Path $projectRoot ('artifacts\paquete-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
foreach ($edition in @('NVIDIA','AMD')) {
& $dotnetExe run --project (Join-Path $projectRoot 'tests\MiIALocal.Tests') -c Release "-p:ForjaEdition=$edition" -- --check-edition $edition
if ($LASTEXITCODE -ne 0) { throw "Falló la prueba de edición $edition." }
$amd = $edition -eq 'AMD'
$prefix = if ($amd) { 'Forja-50-AMD' } else { 'Forja-50' }
$manifestFile = if ($amd) { 'paquete-amd.json' } else { 'paquete.json' }
$folder = if ($amd) { 'app-amd' } else { 'app' }
$appDirectory = Join-Path $output $folder
& $dotnetExe publish (Join-Path $projectRoot 'src\MiIALocal.Desktop') -c Release -r win-x64 --self-contained true "-p:ForjaEdition=$edition" -p:PublishSingleFile=false -p:DebugType=None -p:DebugSymbols=false -o $appDirectory --nologo
if ($LASTEXITCODE -ne 0) { throw 'La publicación falló.' }
if (!$amd) {
    & "$PSScriptRoot/Integrar-Glimmer.ps1" -Aplicacion (Join-Path $appDirectory 'Forja 50.exe')
} else {
    $exe = Join-Path $appDirectory 'Forja 50 AMD.exe'
    $probe = Join-Path $output 'prueba-amd'
    $result = Join-Path $probe 'estado.txt'
    $p = Start-Process -FilePath $exe -WindowStyle Hidden -PassThru -ArgumentList "--data-root `"$probe`" --smoke-amd `"$result`" --smoke-close `"$probe/error.json`""
    if (!$p.WaitForExit(45000) -or $p.ExitCode -ne 0 -or !(Test-Path $result) -or (Get-Content $result -Raw).Trim() -ne 'PASS') { throw 'Falló la prueba de la edición AMD.' }
}
if (!(Test-Path -LiteralPath (Join-Path $appDirectory 'forjita.exe') -PathType Leaf)) {
    throw 'Falta forjita.exe en el paquete. Ejecutá scripts/Compilar-Forjita.ps1 antes de publicar.'
}
foreach ($requiredLicense in @('NOTICE.md','Apache-2.0.txt','ComfyUI-GPL-3.0.txt','SharpCompress-MIT.txt','HiDream-MIT.txt','CC-BY-NC-4.0.txt','Real-ESRGAN-LICENSE.txt')) {
    if (!(Test-Path -LiteralPath (Join-Path $appDirectory ('licenses\visual\' + $requiredLicense)))) { throw "Falta una licencia obligatoria en el paquete: $requiredLicense" }
}
if (!(Test-Path -LiteralPath (Join-Path $appDirectory 'qwen_voice.py'))) { throw 'Falta el motor de voz de Qwen3-TTS.' }
if (!(Test-Path -LiteralPath (Join-Path $appDirectory 'basalt_chat.py'))) { throw 'Falta el adaptador de precarga del chat.' }
if (Get-ChildItem -LiteralPath $appDirectory -Recurse -File | Where-Object { $_.Extension -in '.ninfer','.muse','.basalt','.part','.safetensors','.gguf','.onnx' -or $_.Name -like '*.onnx.data' -or $_.Name -like 'ggml-*.bin' }) { throw 'El paquete contiene archivos de modelo inesperados.' }
if ($amd) {
    Copy-Item -LiteralPath (Join-Path $projectRoot 'docs\AMD.md') -Destination (Join-Path $appDirectory 'PRIMEROS-PASOS.md')
} else {
Copy-Item -LiteralPath (Join-Path $projectRoot 'docs\PRIMEROS-PASOS.md') -Destination $appDirectory
Copy-Item -LiteralPath (Join-Path $projectRoot 'docs\HIDREAM-MIGRACION.md') -Destination $appDirectory
}
[IO.File]::WriteAllText((Join-Path $appDirectory 'portable.flag'), 'Los datos se guardan en la carpeta datos junto al ejecutable.')
$zip = Join-Path $output "$prefix-$version-Portable-win-x64.zip"
Compress-Archive -LiteralPath $appDirectory -DestinationPath $zip
$hash = Get-FileHash -LiteralPath $zip -Algorithm SHA256
$hash | Format-List
$manifest = [pscustomobject]@{Version=$version;File=[IO.Path]::GetFileName($zip);Bytes=(Get-Item -LiteralPath $zip).Length;Sha256=$hash.Hash.ToLowerInvariant();ModelIncluded=$false;GpuTestsExecutedInThisBuild=$false;SourceCommit=$(if ($env:GITHUB_SHA) {$env:GITHUB_SHA} else {'local-development'})}
if ($CompiladorInstalador) {
    if (!(Test-Path -LiteralPath $CompiladorInstalador)) { throw 'No existe el compilador de Inno Setup indicado.' }
    $defines = @()
    if ($amd) { $defines += '/DForjaAMD=1' }
    & $CompiladorInstalador /Q @defines "/DAppSource=$appDirectory" "/DSetupOutput=$output" "/DAppVersionText=$version" (Join-Path $projectRoot 'installer\MiIALocal.iss')
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo compilar el instalador.' }
    $setup = Get-Item -LiteralPath (Join-Path $output "$prefix-$version-Setup.exe")
    $manifest | Add-Member -NotePropertyName Setup -NotePropertyValue ([pscustomobject]@{File=$setup.Name;Bytes=$setup.Length;Sha256=(Get-FileHash -LiteralPath $setup.FullName -Algorithm SHA256).Hash.ToLowerInvariant();Signed=$false})
}
$manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output $manifestFile) -Encoding UTF8
}
Write-Output "Paquete de desarrollo: $output"
