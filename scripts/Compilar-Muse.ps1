#Requires -Version 7.4
[CmdletBinding()]
param([ValidateRange(1,8)][int]$Jobs=4, [switch]$DecodeScratch, [switch]$TextoAntesDeImagen, [switch]$PrefijoCompacto, [switch]$PrefijoCruzado, [switch]$ProgresoVisual, [switch]$Auditoria, [switch]$AtencionMixta)
if (($Auditoria -and $AtencionMixta) -or (($Auditoria -or $AtencionMixta) -and ($DecodeScratch -or $TextoAntesDeImagen -or $PrefijoCompacto -or $PrefijoCruzado -or $ProgresoVisual))) {
    throw 'La auditoría necesita la configuración de referencia sin variantes adicionales.'
}
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    $revision='9be3a836d6a3df722c59a47a205c8e7ac4eaba13'
    $src='artifacts/muse-src'
    $patch=(Resolve-Path build/muse-windows.patch).Path
    if (!(Test-Path "$src/.git")) {
        git clone --no-checkout https://github.com/stort0/muse.git $src
        git -C $src checkout --detach $revision
    }
    if ((git -C $src rev-parse HEAD) -ne $revision) {throw 'Revisión incorrecta de Muse'}
    git -C $src submodule update --init --jobs 3 -- third_party/basalt third_party/glaze third_party/asio
    if (!(Test-Path "$src/src/muse_io.hpp")) {
        git -C $src apply --check $patch
        git -C $src apply $patch
    }
    git -C $src apply --reverse --check $patch
    # SDK portátil compartido con la receta de NInfer. No se instala en el sistema.
    $tools=Join-Path $PWD 'artifacts/muse-tools'
    $sdk=Join-Path $tools 'cuda'
    New-Item -ItemType Directory -Force $sdk | Out-Null
    $extra=@(
        @{Id='profiler'; File='cuda_profiler_api/windows-x86_64/cuda_profiler_api-windows-x86_64-13.4.49-archive.zip'; Sha256='34C38EA6EE834A070EE605799F4488D2A3B05246A36E57FF1D429B11A2A9CC03'}
        @{Id='blas'; File='libcublas/windows-x86_64/libcublas-windows-x86_64-13.7.0.27-archive.zip'; Sha256='FFF93984EE8A85DD8568E4B9000F9E3EF7153F0F73B176756BCBAD3C6622D1F0'}
    )
    $lock=Get-Content build/ninfer-windows.lock.json -Raw | ConvertFrom-Json
    foreach ($a in ($lock.CudaArchives + $extra)) {
        $file=Join-Path $tools ($a.Id+'.zip')
        $url=if ($a.File) {"https://developer.download.nvidia.com/compute/cuda/redist/$($a.File)"} else {$a.Url}
        if (!(Test-Path $file)) {Invoke-WebRequest $url -OutFile $file}
        if ((Get-FileHash $file).Hash -ne $a.Sha256) {throw "SHA-256 incorrecto en $file"}
        $archive=[IO.Compression.ZipFile]::OpenRead($file)
        try {
            foreach ($entry in $archive.Entries) {
                if (!$entry.Name -or $entry.FullName -notmatch '^[^/]+/(.+)$') {continue}
                $relative=$Matches[1]
                if ($a.File -and $relative -notmatch '^include/[^/]+\.h$') {continue}
                $to=[IO.Path]::GetFullPath((Join-Path $sdk $relative))
                if (!$to.StartsWith("$sdk\")) {throw 'Ruta inesperada en el SDK'}
                [IO.Directory]::CreateDirectory((Split-Path $to -Parent)) | Out-Null
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$to,$true)
            }
        } finally {$archive.Dispose()}
    }
    $vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -products '*' -version '[17.0,18.0)' -latest -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if(!$vs){throw 'Falta MSVC 2022'}
    $cm = Join-Path $vs 'Common7/IDE/CommonExtensions/Microsoft/CMake'
    $bat = Join-Path $vs 'VC/Auxiliary/Build/vcvars64.bat'
    & cmd.exe /d /s /c ('"'+$bat+'" -vcvars_ver=14.44 >nul && set') | ForEach-Object { if ($_ -match '^([^=]+)=(.*)$') { [Environment]::SetEnvironmentVariable($matches[1],$matches[2],'Process') } }
    if($LASTEXITCODE){throw 'MSVC'}
    $env:CUDA_PATH=(Resolve-Path artifacts/muse-tools/cuda).Path
    $env:CUDACXX="$env:CUDA_PATH\bin\nvcc.exe"
    $env:Path="$env:CUDA_PATH\bin;$cm\CMake\bin;$cm\Ninja;$env:Path"
    $inc=(Resolve-Path build/muse-optimized.cmake).Path.Replace([char]92,[char]47)
    if ($ProgresoVisual) {
        if ($PrefijoCruzado -or $PrefijoCompacto) { throw 'La traza visual requiere el prefijo normal.' }
        $TextoAntesDeImagen = $true
    }
    if ($PrefijoCruzado) { $PrefijoCompacto = $true }
    if ($PrefijoCompacto) { $TextoAntesDeImagen = $true }
    if ($TextoAntesDeImagen) { $DecodeScratch = $true }
    $out = if ($PrefijoCompacto) { 'artifacts/muse-compact' } elseif ($TextoAntesDeImagen) { 'artifacts/muse-text-first' } elseif ($DecodeScratch) { 'artifacts/muse-decode' } else { 'artifacts/muse-optimized' }
    if ($PrefijoCruzado) { $out = 'artifacts/muse-cross' }
    if ($ProgresoVisual) { $out = 'artifacts/muse-progress' }
    if ($Auditoria) {
        $out = 'artifacts/muse-audit'
        $inc = (Resolve-Path build/muse-audit.cmake).Path.Replace([char]92,[char]47)
    }
    if ($AtencionMixta) { $out = 'artifacts/muse-mixed' }
    $mixed = if ($Auditoria -or $DecodeScratch) { 'OFF' } else { 'ON' }
    $progressFlag = if ($ProgresoVisual) { 'ON' } else { 'OFF' }
    $compact = if ($PrefijoCruzado) { 'CROSS' } elseif ($PrefijoCompacto) { 'ON' } else { 'OFF' }
    $beforeImage = if ($TextoAntesDeImagen) { 'ON' } else { 'OFF' }
    $scratch = if ($DecodeScratch) { 'ON' } else { 'OFF' }
    cmake -S $src -B $out -G Ninja "-DFORJA_TEST_MIXED_ATTN=$mixed" "-DFORJA_TEST_VISUAL_PROGRESS=$progressFlag" "-DFORJA_TEST_COMPACT_PREFIX=$compact" "-DFORJA_TEST_TEXT_BEFORE_IMAGE=$beforeImage" "-DFORJA_TEST_DECODE_SCRATCH=$scratch" -DCMAKE_BUILD_TYPE=Release -DCMAKE_CUDA_ARCHITECTURES=120a -DBASALT_NVTX=OFF -DFORJA_TEST_DRAFT_VISION=ON -DFORJA_TEST_DIRECT_TOOLS=ON "-DCMAKE_PROJECT_muse_INCLUDE=$inc"
    if ($DecodeScratch -or $Auditoria -or $AtencionMixta) {
        cmake --build $out --target muse --parallel $Jobs
        & "$out/muse.exe" --help
        return
    }
    cmake --build $out --target muse muse-bench --parallel $Jobs
    cl /nologo /O2 /std:c++20 /MT /EHsc /utf-8 /Iartifacts/muse-src/src /Iartifacts/muse-src/third_party/basalt/include /Iartifacts/muse-src/third_party/basalt/src tests/MuseCount.cpp /Foartifacts/muse-optimized/MuseCount.obj /Feartifacts/muse-optimized/MuseCount.exe artifacts/muse-optimized/muse_core.lib artifacts/muse-optimized/basalt/tokenizer.lib artifacts/muse-optimized/basalt/core.lib artifacts/muse-optimized/basalt/platform.lib artifacts/muse-optimized/basalt/model_file.lib
    & ./artifacts/muse-optimized/muse.exe --help
    & ./artifacts/muse-optimized/muse-bench.exe --help
} finally {Pop-Location}
