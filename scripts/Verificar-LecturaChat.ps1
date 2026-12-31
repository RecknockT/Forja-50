#Requires -Version 7.4
param(
    [Parameter(Mandatory)][ValidateSet('glimmer','basalt10','basalt12')][string]$Motor,
    [Parameter(Mandatory)][ValidateSet(96,128)][int]$ContextoK,
    [Parameter(Mandatory)][string]$Datos,
    [Parameter(Mandatory)][string]$Aplicacion,
    [string]$CopiaFria,
    [switch]$Imagenes,
    [switch]$AnillosVision,
    [switch]$EjemplosDirectos,
    [switch]$PrepararVision,
    [switch]$PausaAdjunto,
    [switch]$LecturaFija,
    [switch]$Alto,
    [switch]$CapturasCodigo,
    [switch]$Expertos6,
    [switch]$Expertos625
)
$ErrorActionPreference = 'Stop'
if ($PrepararVision -and !$EjemplosDirectos) { throw 'La precarga requiere ejemplos directos.' }
if ($PausaAdjunto -and !$Imagenes) { throw 'La comparación de adjuntos requiere imágenes.' }
if ($EjemplosDirectos -and !$AnillosVision) { throw 'Los ejemplos directos requieren -AnillosVision.' }
if ($Expertos6 -and $Expertos625) { throw 'Elegí un único presupuesto de expertos.' }
if (($Expertos6 -or $Expertos625) -and $Motor -ne 'basalt12') { throw 'El presupuesto reducido requiere Basalt 0.12.' }
if ($CapturasCodigo -and (!$Imagenes -or !$LecturaFija)) {
    throw 'La segunda tanda de capturas requiere -Imagenes y -LecturaFija.'
}
if ($AnillosVision -and (!$Imagenes -or $Motor -ne 'glimmer')) {
    throw 'El ensayo de anillos requiere -Motor glimmer -Imagenes.'
}
$app = (Resolve-Path -LiteralPath $Aplicacion).Path
$runtime = (Resolve-Path -LiteralPath (Join-Path $Datos 'runtime')).Path
$models = (Resolve-Path -LiteralPath (Join-Path $Datos 'models')).Path
if ($CopiaFria) {
    if ($AnillosVision -or $Motor -eq 'basalt12') { throw 'Usar el perfil de desarrollo habitual.' }
    $models = (Resolve-Path -LiteralPath $CopiaFria).Path
    $volume = [IO.Path]::GetPathRoot($models).TrimEnd('\')
    function Get-ForjaVolumeRead {
        $counter = Get-CimInstance Win32_PerfRawData_PerfDisk_LogicalDisk -Filter "Name='$volume'"
        if (!$counter) { throw 'Falta contador de lectura del volumen.' }
        return [long]$counter.DiskReadBytesPersec
    }
}
$base = (Resolve-Path (Join-Path $PSScriptRoot '../artifacts')).Path
function Get-ForjaFreeVideoMemory {
    $cards = @(nvidia-smi --query-gpu=memory.free --format=csv,noheader,nounits)
    if ($LASTEXITCODE -or $cards.Count -ne 1) { throw 'La medición requiere una sola GPU NVIDIA.' }
    return [int]$cards[0]
}
if ((Get-ForjaFreeVideoMemory) -lt 14600 -or (Get-Process -Name basalt,muse -ErrorAction SilentlyContinue)) {
    throw 'GPU ocupada.'
}
$variant = if ($EjemplosDirectos) { 'directos' } elseif ($AnillosVision) { 'anillos' } else { $Motor }
$root = Join-Path $base ("smoke-$variant-$ContextoK-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root | Out-Null
$report = Join-Path $root 'report'
$link = Join-Path $root 'runtime'
$samples = Join-Path $root 'samples.csv'
if (-not ('ForjaChatMemory' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class ForjaChatMemory {
    [StructLayout(LayoutKind.Sequential)]
    public struct Performance {
        public uint Size;
        public UIntPtr CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable,
            SystemCache, KernelTotal, KernelPaged, KernelNonpaged, PageSize;
        public uint HandleCount, ProcessCount, ThreadCount;
    }
    [DllImport("psapi.dll", SetLastError=true)]
    private static extern bool GetPerformanceInfo(out Performance info, uint size);
    public static long[] AvailableMiB() {
        Performance info;
        if (!GetPerformanceInfo(out info, (uint)Marshal.SizeOf<Performance>()))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        long bytes = (long)info.PageSize.ToUInt64();
        return new long[] { (long)info.PhysicalAvailable.ToUInt64() * bytes / 1048576,
            ((long)info.CommitLimit.ToUInt64() - (long)info.CommitTotal.ToUInt64()) * bytes / 1048576 };
    }
}
'@
}
@{
    EngineMode=4
    ReasoningLevel=$(if ($Alto) { 2 } else { 1 })
    UseRecommendedEngine=$false
    UseRecommendedProfile=$true
    AutomaticContext=$false
    ContextTokens=$ContextoK*1024
    ModelDirectory=$models
    ImportedBasaltModel=$(if ($CopiaFria -and $Motor -eq 'glimmer') { Join-Path $models 'Muse-Glimmer-1.5-30B.muse' } else { '' })
    Permissions=3
} | ConvertTo-Json | Set-Content (Join-Path $root 'settings.json') -Encoding utf8NoBOM
Write-Output $root
$process = $null
New-Item -ItemType Junction -Path $link -Target $runtime | Out-Null
try {
    $arguments = '--data-root',('"'+$root+'"'),'--smoke-engine',$Motor,'--smoke-read','--smoke-chat',('"'+$report+'"')
    if ($Imagenes) { $arguments += '--smoke-images' }
    if ($CapturasCodigo) { $arguments += '--smoke-code-images' }
    if ($Expertos6) { $arguments += '--smoke-experts-6' }
    if ($Expertos625) { $arguments += '--smoke-experts-625' }
    if ($LecturaFija) { $arguments += '--smoke-paired-read' }
    if ($AnillosVision) { $arguments += '--smoke-draft-vision' }
    if ($EjemplosDirectos) { $arguments += '--smoke-direct-tools' }
    if ($PrepararVision) { $arguments += '--smoke-prepare-vision' }
    if ($CopiaFria) {
        $arguments += '--smoke-cold-pack'
        $startBytes = Get-ForjaVolumeRead
        $readBytes = $null
    }
    if ($PausaAdjunto) { $arguments += '--smoke-attachment-delay' }
    $process = Start-Process -FilePath $app -ArgumentList $arguments -PassThru -WindowStyle Hidden -Environment @{USERPROFILE=$root}
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while (!$process.WaitForExit(500)) {
        if ($clock.Elapsed.TotalMinutes -gt 10) { throw 'La ventana de prueba sigue abierta. Se conserva el entorno.' }
        $process.Refresh()
        if ($CopiaFria -and $null -eq $readBytes -and (Test-Path "$report/chat-visible.txt")) {
            $readBytes = (Get-ForjaVolumeRead) - $startBytes
            @{volumeReadBytes=$readBytes;chatMs=$clock.ElapsedMilliseconds} | ConvertTo-Json | Set-Content "$root/disk.json"
        }
        $free = Get-ForjaFreeVideoMemory
        $memory = [ForjaChatMemory]::AvailableMiB()
        $engine = Get-Process -Name muse,basalt -ErrorAction SilentlyContinue |
            Where-Object { $_.Path -like "$base\*" -or $_.Path -like "$runtime\*" } | Select-Object -First 1
        [pscustomobject]@{
            ms=$clock.ElapsedMilliseconds
            freeMiB=$free
            ramFreeMiB=$memory[0]
            commitFreeMiB=$memory[1]
            uiMiB=[math]::Round($process.WorkingSet64/1MB,1)
            motorMiB=[math]::Round($engine.WorkingSet64/1MB,1)
            chat=(Test-Path "$root/logs/browser-navigation.log")
            reading=(Test-Path "$report/chat-visible.txt")
            images=($Imagenes -and (Test-Path "$report/lectura.json"))
            codeImages=($CapturasCodigo -and (Test-Path "$report/vision.json"))
        } | Export-Csv -LiteralPath $samples -Append
    }
    $result = Get-Content "$report/resultado.json" -Raw | ConvertFrom-Json
    if ($Alto -and $Motor -eq 'basalt10') {
        $cfg = Get-Content "$root/basalt.json" -Raw | ConvertFrom-Json
        $settings = Get-Content "$root/settings.json" -Raw | ConvertFrom-Json
        if ($settings.ReasoningLevel -ne 2 -or $cfg.models[0].'reasoning-budget-tokens' -ne 4096) {
            throw 'No se confirmó Qwen4 en alto.'
        }
    }
    $budget = if ($Expertos625) { '6.25' } else { '6' }
    if (($Expertos6 -or $Expertos625) -and !(Select-String -Path "$root/logs/modelo*.out.log" -Pattern "resident-budget=$([regex]::Escape($budget))GiB\s" -Quiet)) {
        throw "El servidor no confirmó la prueba de $budget GiB."
    }
    if ($result.status -ne 'PASS') { throw $result.error }
    if ($result.context -ne ($ContextoK * 1024)) { throw 'Se activó otro contexto.' }
    $read = Get-Content "$report/lectura.json" -Raw | ConvertFrom-Json
    if ([bool]$read.paired -ne [bool]$LecturaFija) { throw 'La lectura no usó el modo solicitado.' }
    if (!$read.exact -or $read.errors -or $read.tools -lt 1) { throw 'Falló la lectura.' }
    $read
    if ($Imagenes) {
        if ($AnillosVision) {
            $released = @(Select-String -Path "$root/logs/modelo*.err.log" -Pattern 'vision released draft rings MiB=')
            if ($released.Count -ne (1 + [int][bool]$CapturasCodigo)) { throw 'Se esperaba una liberación de anillos por lote nuevo.' }
        }
        $vision = Get-Content "$report/vision.json" -Raw | ConvertFrom-Json
        if (!$vision.exact) { throw 'Falló la comprobación visual.' }
        $vision | ConvertTo-Json -Compress
        if ($CapturasCodigo) {
            $code = Get-Content "$report/codigo.json" -Raw | ConvertFrom-Json
            if (!$code.exact -or $code.context -ne $ContextoK * 1024) { throw 'Falló la lectura visual de código.' }
            $code | ConvertTo-Json -Compress
        }
    }
} finally {
    # Quitar exclusivamente el enlace temporal una vez que terminó la aplicación.
    $item = Get-Item -LiteralPath $link
    if ((!$process -or $process.HasExited) -and $item.LinkType -eq 'Junction' -and $item.Target -eq $runtime) {
        [IO.Directory]::Delete($link, $false)
    }
}
