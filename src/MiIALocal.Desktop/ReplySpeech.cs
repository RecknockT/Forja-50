using System.Text;
using System.Windows.Media;
using MiIALocal.Core;
using System.Diagnostics;
using System.Media;

namespace MiIALocal.Desktop;

internal sealed record ReplyVoice(string Id, string Label, PocketVoice? Pocket = null)
{
    public string? Requirement => Id switch
    {
        _ when Pocket is { Ready: false } => $"Pulsá Probar voz para preparar JARVIS (aprox. {Pocket.DownloadMB} MB).",
        "claude" when !File.Exists(Piper) || !File.Exists(Model) || !File.Exists(Model + ".json")
            => "Claude requiere PIPER_EXE y PIPER_CLAUDE_MODEL con el modelo ONNX y su archivo .onnx.json.",
        _ => null
    };
    public static string? Piper => Environment.GetEnvironmentVariable("PIPER_EXE");
    public static string? Model => Environment.GetEnvironmentVariable("PIPER_CLAUDE_MODEL");
    public override string ToString() => Label;
}

internal sealed class ReplySpeech : IDisposable
{
    private CancellationTokenSource? pending;
    private SoundPlayer? player;

    private MediaPlayer? sample;

    public bool TryPreview(ReplyVoice voice, string root)
    {
        if (voice.Id != "claude") return false;
        var file = Path.Combine(root, "muestras", "claude.mp3");
        if (!File.Exists(file)) return false;
        Dispose();
        sample = new MediaPlayer();
        sample.Open(new Uri(file));
        sample.Play();
        return true;
    }

    public async Task SpeakAsync(ReplyVoice voice, string text)
    {
        Dispose();
        using var request = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        pending = request;
        try
        {
            var audio = await LocalAsync(voice.Pocket, text, request.Token);
            request.Token.ThrowIfCancellationRequested();
            player = new SoundPlayer(new MemoryStream(audio));
            player.Load();
            await Task.Run(player.PlaySync);
            request.Token.ThrowIfCancellationRequested();
        }
        finally { if (pending == request) pending = null; }
    }

    private static async Task<byte[]> LocalAsync(PocketVoice? voice, string text, CancellationToken ct)
    {
        var file = Path.Combine(Path.GetTempPath(), $"forja-{Guid.NewGuid():N}.wav");
        var start = voice is null ? new ProcessStartInfo(ReplyVoice.Piper!)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            StandardInputEncoding = new UTF8Encoding(false),
            ArgumentList = { "-m", ReplyVoice.Model!, "-f", file }
        } : new ProcessStartInfo(voice.Executable)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = voice.Folder,
            ArgumentList = { "generate", "--device", "cpu", "--config", "voice.yaml",
                "--voice", PocketVoice.SpeakerFile, "--output-path", file, "--text=" + text }
        };
        start.Environment["HF_HUB_OFFLINE"] = "1";
        start.Environment.Remove("HF_TOKEN");
        start.Environment.Remove("FISH_API_KEY");
        start.Environment.Remove("SPEECH_KEY");
        using var process = Process.Start(start) ?? throw new InvalidOperationException();
        try
        {
            if (start.RedirectStandardInput)
            {
                await process.StandardInput.WriteLineAsync(text.AsMemory(), ct);
                process.StandardInput.Close();
            }
            await process.WaitForExitAsync(ct);
            if (process.ExitCode != 0) throw new InvalidOperationException();
            var wav = await File.ReadAllBytesAsync(file, ct);
            voice?.ApplyStyle(wav);
            return wav;
        }
        finally
        {
            if (!process.HasExited)
            {
                try { process.Kill(); } catch (InvalidOperationException) when (process.HasExited) { }
                await process.WaitForExitAsync();
            }
            File.Delete(file);
        }
    }

    public void Dispose()
    {
        pending?.Cancel();
        sample?.Close();
        sample = null;
        player?.Stop();
        player?.Dispose();
        player = null;
    }
}
