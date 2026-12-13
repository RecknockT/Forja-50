using MiIALocal.Core;
using System.Diagnostics;
using NAudio.Wave;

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
    private readonly SemaphoreSlim output = new(1, 1);

    public async Task SpeakAsync(ReplyVoice voice, string text)
    {
        Stop();
        using var request = new CancellationTokenSource();
        pending = request;
        var ct = request.Token;
        try
        {
            // Keep process startup, audio processing and driver calls off the WPF dispatcher.
            await Task.Run(async () =>
            {
                await output.WaitAsync(ct);
                try
                {
                    foreach (var part in PocketVoice.SpeechParts(text))
                    {
                        ct.ThrowIfCancellationRequested();
                        using var synthesis = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        synthesis.CancelAfter(TimeSpan.FromSeconds(90));
                        var audio = await LocalAsync(voice, part, synthesis.Token);
                        await PlayAsync(audio, ct);
                    }
                }
                finally { output.Release(); }
            }, ct);
            ct.ThrowIfCancellationRequested();
        }
        finally { if (pending == request) pending = null; }
    }

    private static async Task PlayAsync(byte[] audio, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var stream = new MemoryStream(audio, writable: false);
        using var reader = new WaveFileReader(stream);
        using var player = new WaveOutEvent { DesiredLatency = 120 };
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        player.PlaybackStopped += (_, e) =>
        {
            if (e.Exception is { } error) finished.TrySetException(error);
            else finished.TrySetResult();
        };
        player.Init(reader);
        ct.ThrowIfCancellationRequested();
        player.Play();
        try { await finished.Task.WaitAsync(reader.TotalTime + TimeSpan.FromSeconds(5), ct); }
        finally { player.Stop(); }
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

    public void Stop() => pending?.Cancel();
    public void Dispose() => Stop();
}
