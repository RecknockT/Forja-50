using MiIALocal.Core;
using System.Diagnostics;
using System.Media;

namespace MiIALocal.Desktop;

internal sealed record ReplyVoice(string Id, string Label, PocketVoice? Pocket = null)
{
    public string? Requirement => Pocket is { Ready: false }
        ? $"Pulsá Probar voz para preparar JARVIS (aprox. {Pocket.DownloadMB} MB)." : null;
    public override string ToString() => Label;
}

internal sealed class ReplySpeech : IDisposable
{
    private CancellationTokenSource? pending;
    private SoundPlayer? player;

    public async Task SpeakAsync(ReplyVoice voice, string text)
    {
        Dispose();
        using var request = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        pending = request;
        try
        {
            var audio = await LocalAsync(voice, text, request.Token);
            request.Token.ThrowIfCancellationRequested();
            player = new SoundPlayer(new MemoryStream(audio));
            player.Load();
            await Task.Run(player.PlaySync);
            request.Token.ThrowIfCancellationRequested();
        }
        finally { if (pending == request) pending = null; }
    }

    private static async Task<byte[]> LocalAsync(ReplyVoice selected, string text, CancellationToken ct)
    {
        var voice = selected.Pocket ?? throw new InvalidOperationException("Elegí JARVIS para leer las respuestas.");
        var file = Path.Combine(Path.GetTempPath(), $"forja-{Guid.NewGuid():N}.wav");
        var start = new ProcessStartInfo(voice.Executable)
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
            await process.WaitForExitAsync(ct);
            if (process.ExitCode != 0) throw new InvalidOperationException();
            var wav = await File.ReadAllBytesAsync(file, ct);
            voice.ApplyStyle(wav);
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
        player?.Stop();
        player?.Dispose();
        player = null;
    }
}
