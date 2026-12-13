using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace MiIALocal.Desktop;

internal static class WindowsDictation
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", EntryPoint = "keybd_event")]
    private static extern void KeyEvent(byte key, byte scan, uint flags, UIntPtr extraInfo);

    public static bool OpenOnline(IntPtr owner)
    {
        if (owner == IntPtr.Zero || GetForegroundWindow() != owner) return false;
        const byte windows = 0x5B;
        const byte h = 0x48;
        const uint extended = 1, up = 2;
        KeyEvent(windows, 0, extended, UIntPtr.Zero);
        KeyEvent(h, 0, 0, UIntPtr.Zero);
        KeyEvent(h, 0, up, UIntPtr.Zero);
        KeyEvent(windows, 0, extended | up, UIntPtr.Zero);
        return true;
    }

    private const string Recognize = """
        $ErrorActionPreference = 'Stop'
        [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
        try {
            Add-Type -AssemblyName System.Runtime.WindowsRuntime
            $asTaskGeneric = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
                $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'
            })[0]
            function AwaitWinRt($op, $type) {
                $netTask = $asTaskGeneric.MakeGenericMethod($type).Invoke($null, @($op))
                $netTask.Wait(-1) | Out-Null
                $netTask.Result
            }
            [Windows.Media.SpeechRecognition.SpeechRecognizer, Windows.Media.SpeechRecognition, ContentType=WindowsRuntime] | Out-Null
            $winRtLangs = [Windows.Media.SpeechRecognition.SpeechRecognizer]::SupportedTopicLanguages | Where-Object { $_.LanguageTag -like 'es*' }
            $uiTag = [Globalization.CultureInfo]::CurrentUICulture.Name
            $winRtLang = $winRtLangs | Where-Object { $_.LanguageTag -eq $uiTag } | Select-Object -First 1
            if (!$winRtLang) { $winRtLang = $winRtLangs | Select-Object -First 1 }
            if ($winRtLang) {
                $rec = New-Object Windows.Media.SpeechRecognition.SpeechRecognizer($winRtLang)
                try {
                    $rec.Timeouts.InitialSilenceTimeout = [TimeSpan]::FromSeconds(10)
                    $rec.Timeouts.EndSilenceTimeout = [TimeSpan]::FromSeconds(1.2)
                    $rec.Timeouts.BabbleTimeout = [TimeSpan]::FromSeconds(15)
                    $comp = AwaitWinRt ($rec.CompileConstraintsAsync()) ([Windows.Media.SpeechRecognition.SpeechRecognitionCompilationResult])
                    if ($comp.Status -eq 'Success') {
                        try {
                            $res = AwaitWinRt ($rec.RecognizeAsync()) ([Windows.Media.SpeechRecognition.SpeechRecognitionResult])
                            switch ($res.Status.ToString()) {
                                'Success' { if ($res.Text) { [Console]::Write($res.Text) }; exit 0 }
                                'TimeoutExceeded' { exit 0 }
                                'UserCanceled' { exit 0 }
                                'MicrophoneUnavailable' { exit 5 }
                                'NetworkFailure' { exit 6 }
                                'AudioQualityFailure' { exit 7 }
                                'TopicLanguageNotSupported' { break }
                                default { [Console]::Write($res.Status.ToString()); exit 8 }
                            }
                        } catch {
                            if ($_.Exception.ToString() -match '0x80045509|privacy policy') { exit 4 }
                            throw
                        }
                    }
                } finally { $rec.Dispose() }
            }

            Add-Type -AssemblyName System.Speech
            $recognizers = [System.Speech.Recognition.SpeechRecognitionEngine]::InstalledRecognizers()
            $spanish = $recognizers | Where-Object { $_.Culture.TwoLetterISOLanguageName -eq 'es' }
            $recognizer = $spanish | Where-Object { $_.Culture.Name -eq $uiTag } | Select-Object -First 1
            if (!$recognizer) { $recognizer = $spanish | Select-Object -First 1 }
            if (!$recognizer) { exit 2 }
            $engine = New-Object System.Speech.Recognition.SpeechRecognitionEngine($recognizer)
            try {
                $engine.SetInputToDefaultAudioDevice()
                $engine.LoadGrammar((New-Object System.Speech.Recognition.DictationGrammar))
                $engine.InitialSilenceTimeout = [TimeSpan]::FromSeconds(10)
                $engine.EndSilenceTimeout = [TimeSpan]::FromSeconds(1.2)
                $result = $engine.Recognize([TimeSpan]::FromSeconds(15))
                if ($result) { [Console]::Write($result.Text) }
            } finally { $engine.Dispose() }
        } catch { exit 3 }
        """;

    public static async Task<string> CaptureAsync(CancellationToken cancellationToken)
    {
        var executable = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var argument in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand",
            Convert.ToBase64String(Encoding.Unicode.GetBytes(Recognize)) })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("No se pudo iniciar el dictado.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(25));
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(deadline.Token);
            await process.WaitForExitAsync(deadline.Token);
            var text = (await output).Trim();
            return process.ExitCode switch
            {
                0 => text,
                2 => throw new InvalidOperationException("Instalá el reconocimiento de voz en español desde Configuración de Windows."),
                4 => throw new InvalidOperationException("Activá el reconocimiento de voz en Configuración > Privacidad y seguridad > Voz."),
                5 => throw new InvalidOperationException("Windows no detectó un micrófono disponible."),
                6 => throw new InvalidOperationException("Sin conexión para el reconocimiento de voz en línea de Windows."),
                7 => throw new InvalidOperationException("No se entendió el audio. Acercate al micrófono o subí su volumen."),
                8 => throw new InvalidOperationException($"Error de reconocimiento de voz ({text})."),
                _ => throw new InvalidOperationException("Windows no pudo iniciar el dictado. Revisá el micrófono predeterminado y sus permisos."),
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException("Se agotó el tiempo del dictado. Podés volver a intentarlo.");
        }
        finally
        {
            if (!process.HasExited)
            {
                try { process.Kill(); }
                catch (InvalidOperationException) when (process.HasExited) { }
                await process.WaitForExitAsync();
            }
        }
    }
}
