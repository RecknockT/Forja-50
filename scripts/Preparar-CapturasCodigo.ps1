# Genera entradas de prueba locales a partir de constantes públicas del proyecto.
param([switch]$TercerLote,[switch]$LotePublico)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot
if ($LotePublico -and $TercerLote) { throw 'Elegí un solo lote.' }
$out = Join-Path $root $(if ($TercerLote) {'artifacts/vision-codigo-nuevo'} else {'artifacts/vision-codigo'})
if ($LotePublico) { $out = Join-Path $root 'artifacts/vision-publico' }
if (Test-Path $out) { throw 'Ya existen las capturas de código. Se conservan sin cambios.' }
$cases = @(
    @{ Class='BasaltProfile'; Width=1920; Height=1080; Names=@('Automatic128VramMiB','NormalCacheMiB','ReserveMiB') }
    @{ Class='QwenPlannerProfile'; Width=1080; Height=1920; Names=@('ExtendedContext','PlaybackReserveMiB','Context') }
    @{ Class='BasaltProfile'; Width=3840; Height=2160; Names=@('ReserveMiB','Automatic128VramMiB','NormalCacheMiB') }
)
if ($TercerLote) {
    $cases = @(
        @{ Class='Configuration'; Width=1920; Height=1080; Names=@('HistoryBudget','Context','MaxOutput'); Values=@(24576,65536,8192) }
        @{ Class='Ninfer5080Profile'; Width=1080; Height=1920; Names=@('PrefillChunk','DraftTokens','PendingTimeoutMs'); Values=@(896,3,180000) }
        @{ Class='InklingProfile'; Width=3840; Height=2160; Names=@('MinimumFreeMiB','ThinkingTokens','ExperimentalMinimumFreeMiB'); Values=@(14250,2048,14750) }
    )
}
if ($LotePublico) {
    $cases = @(
        @{ Class='Ninfer5080Profile'; Width=1920; Height=1080; Names=@('VisionMaxTokens','MaxPendingRequests','DefaultContext'); Values=@(2048,16,65536) }
        @{ Class='Configuration'; Width=1080; Height=1920; Names=@('GenerationReserve','HistoryBudget','MaxOutput'); Values=@(8192,24576,8192) }
        @{ Class='InklingProfile'; Width=3840; Height=2160; Names=@('DraftTokens','MaxExperimentalContext','ThinkingTokens'); Values=@(3,131072,2048) }
        @{ Class='Ninfer5080Profile'; Width=1080; Height=1920; Names=@('PrefillChunk','MaxOutput','ThinkingBudget'); Values=@(896,8192,2048); Alt='-b' }
    )
}
$null = New-Item -ItemType Directory -Path $out
foreach ($case in $cases) {
    $source = Get-Content -LiteralPath (Join-Path $root "src/MiIALocal.Core/$($case.Class).cs")
    $lines = foreach ($name in $case.Names) {
        $found = @($source | Where-Object { $_ -cmatch "^\s*public const int $name = [0-9]+;$" })
        if ($found.Count -ne 1) { throw "Revisar la definición de $name" }
        if (($TercerLote -or $LotePublico) -and $found[0].Trim() -cne "public const int $name = $($case.Values[[array]::IndexOf($case.Names,$name)]);") {
            throw "Cambió el valor de $name"
        }
        $found[0].Trim()
    }
    $image = [Drawing.Bitmap]::new($case.Width, $case.Height)
    $canvas = [Drawing.Graphics]::FromImage($image)
    $font = [Drawing.Font]::new('Consolas', [single]($case.Width / 31), [Drawing.GraphicsUnit]::Pixel)
    try {
        $canvas.Clear($(if ($LotePublico) { [Drawing.Color]::AliceBlue } else { [Drawing.Color]::FromArgb(24, 28, 36) }))
        $canvas.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
        $canvas.DrawString($case.Class + '.cs', $font, $(if ($LotePublico) { [Drawing.Brushes]::DarkCyan } else { [Drawing.Brushes]::SkyBlue }), 30, 30)
        for ($i=0; $i -lt $lines.Count; $i++) {
            $line = $lines[$i]
            if ($canvas.MeasureString($line, $font).Width -gt $case.Width - 60) { throw 'Línea recortada' }
            $canvas.DrawString($line, $font, $(if ($LotePublico) { [Drawing.Brushes]::MidnightBlue } else { [Drawing.Brushes]::White }), 30, [single]($case.Height * (0.25 + 0.2 * $i)))
        }
        $image.Save((Join-Path $out "$($case.Width)x$($case.Height)$($case.Alt).png"), [Drawing.Imaging.ImageFormat]::Png)
    } finally {
        $font.Dispose()
        $canvas.Dispose()
        $image.Dispose()
    }
}
