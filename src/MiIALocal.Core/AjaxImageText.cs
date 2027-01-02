using System.Text.RegularExpressions;

namespace MiIALocal.Core;

internal static class AjaxImageText
{
    // Use the installed Windows OCR engine. Only image bytes cross stdin, never part of a command.
    private const string Read = """
        $ErrorActionPreference='Stop'
        Add-Type -AssemblyName System.Runtime.WindowsRuntime
        $asTask=[System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
          $_.Name -eq 'AsTask' -and $_.IsGenericMethod -and $_.GetParameters().Count -eq 1 -and
          $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation' + [char]96 + '1'
        } | Select-Object -First 1
        function Wait-LocalResult($operation,[type]$type) {
          $task=$asTask.MakeGenericMethod($type).Invoke($null,@($operation))
          $task.GetAwaiter().GetResult()
        }
        $ocr=[Windows.Media.Ocr.OcrEngine,Windows.Foundation,ContentType=WindowsRuntime]::TryCreateFromUserProfileLanguages()
        if (!$ocr) { exit 0 }
        $bytes=[Convert]::FromBase64String([Console]::ReadLine())
        $mem=[IO.MemoryStream]::new($bytes)
        $stream=[System.IO.WindowsRuntimeStreamExtensions]::AsRandomAccessStream($mem)
        $decoderType=[Windows.Graphics.Imaging.BitmapDecoder,Windows.Foundation,ContentType=WindowsRuntime]
        $decoder=Wait-LocalResult ($decoderType::CreateAsync($stream)) $decoderType
        if ([long]$decoder.PixelWidth * $decoder.PixelHeight -gt 34000000) { exit 0 }
        $bmp=Wait-LocalResult ($decoder.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap,Windows.Foundation,ContentType=WindowsRuntime])
        $result=Wait-LocalResult ($ocr.RecognizeAsync($bmp)) ([Windows.Media.Ocr.OcrResult,Windows.Foundation,ContentType=WindowsRuntime])
        $result.Text
        if ($result.Text -notmatch '\d\s*:\s*\d' -and $decoder.PixelWidth -le 2048 -and $decoder.PixelHeight -le 2048) {
          $transform=[Windows.Graphics.Imaging.BitmapTransform,Windows.Foundation,ContentType=WindowsRuntime]::new()
          foreach ($scale in @(0.75,1.5,0.35)) {
            $transform.ScaledWidth=[uint32]($decoder.PixelWidth*$scale)
            $transform.ScaledHeight=[uint32]($decoder.PixelHeight*$scale)
            $scaled=Wait-LocalResult ($decoder.GetSoftwareBitmapAsync('Bgra8','Ignore',$transform,'IgnoreExifOrientation','DoNotColorManage')) ([Windows.Graphics.Imaging.SoftwareBitmap])
            $retry=Wait-LocalResult ($ocr.RecognizeAsync($scaled)) ([Windows.Media.Ocr.OcrResult])
            if ($retry.Text -match '\d\s*:\s*\d') { $retry.Text; break }
          }
        }
        """;

    internal static async Task<string?> TimeAsync(byte[] image,string prompt,CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows() || image.Length>8*1024*1024 || !Regex.IsMatch(AjaxContext.Normalize(prompt),@"\b(hora|horario|turno)\b")) return null;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(6));
        try
        {
            var text=await AjaxMaintenance.ReadAsync(Read,timeout.Token,input:Convert.ToBase64String(image));
            return SingleTime(text);
        }
        catch(Exception) when (!ct.IsCancellationRequested) { return null; }
    }
    internal static string? SingleTime(string text)
    {
        var times=Regex.Matches(text,@"(?<![\d:])(?:[01]?\d|2[0-3])\s*:\s*[0-5]\d(?![\d:])");
        return times.Count==1 ? Regex.Replace(times[0].Value,@"\s","").PadLeft(5,'0') : null;
    }
}
