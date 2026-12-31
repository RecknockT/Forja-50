# Genera entradas de prueba locales a partir de constantes públicas del proyecto.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'artifacts/vision-codigo'
if (Test-Path $out) { throw 'Ya existen las capturas de código. Se conservan sin cambios.' }
$cases = @(
    @{ Class='BasaltProfile'; Width=1920; Height=1080; Names=@('Automatic128VramMiB','NormalCacheMiB','ReserveMiB') }
    @{ Class='QwenPlannerProfile'; Width=1080; Height=1920; Names=@('ExtendedContext','PlaybackReserveMiB','Context') }
    @{ Class='BasaltProfile'; Width=3840; Height=2160; Names=@('ReserveMiB','Automatic128VramMiB','NormalCacheMiB') }
)
$null = New-Item -ItemType Directory -Path $out
foreach ($case in $cases) {
    $source = Get-Content -LiteralPath (Join-Path $root "src/MiIALocal.Core/$($case.Class).cs")
    $lines = foreach ($name in $case.Names) {
        $found = @($source | Where-Object { $_ -cmatch "^\s*public const int $name = [0-9]+;$" })
        if ($found.Count -ne 1) { throw "Revisar la definición de $name" }
        $found[0].Trim()
    }
    $image = [Drawing.Bitmap]::new($case.Width, $case.Height)
    $canvas = [Drawing.Graphics]::FromImage($image)
    $font = [Drawing.Font]::new('Consolas', [single]($case.Width / 31), [Drawing.GraphicsUnit]::Pixel)
    try {
        $canvas.Clear([Drawing.Color]::FromArgb(24, 28, 36))
        $canvas.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
        $canvas.DrawString($case.Class + '.cs', $font, [Drawing.Brushes]::SkyBlue, 30, 30)
        for ($i=0; $i -lt $lines.Count; $i++) {
            $line = $lines[$i]
            if ($canvas.MeasureString($line, $font).Width -gt $case.Width - 60) { throw 'Línea recortada' }
            $canvas.DrawString($line, $font, [Drawing.Brushes]::White, 30, [single]($case.Height * (0.25 + 0.2 * $i)))
        }
        $image.Save((Join-Path $out "$($case.Width)x$($case.Height).png"), [Drawing.Imaging.ImageFormat]::Png)
    } finally {
        $font.Dispose()
        $canvas.Dispose()
        $image.Dispose()
    }
}
