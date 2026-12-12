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
            Add-Type -AssemblyName System.Speech
            $recognizers = [System.Speech.Recognition.SpeechRecognitionEngine]::InstalledRecognizers()
            $spanish = $recognizers | Where-Object { $_.Culture.TwoLetterISOLanguageName -eq 'es' }
            $recognizer = $spanish | Where-Object { $_.Culture.Name -eq [Globalization.CultureInfo]::CurrentUICulture.Name } | Select-Object -First 1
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
