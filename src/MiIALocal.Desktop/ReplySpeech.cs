using MiIALocal.Core;
using System.Diagnostics;
using NAudio.Wave;

namespace MiIALocal.Desktop;

internal sealed record ReplyVoice(string Id, string Label, PocketVoice? Pocket = null, QwenVoice? Qwen = null)
{
    public string? Requirement => Qwen is { Ready: false }
        ? $"Pulsá Probar voz para preparar Qwen3-TTS (aprox. {Qwen.DownloadMB} MB para ambas voces)."
        : Pocket is { Ready: false }
        ? $"Pulsá Probar voz para preparar JARVIS (aprox. {Pocket.DownloadMB} MB)." : null;
    public override string ToString() => Label;
}

internal sealed class ReplySpeech : IDisposable
{
    private CancellationTokenSource? pending;
    private readonly SemaphoreSlim output = new(1, 1);
    private readonly QwenVoiceWorker worker = new();

    public async Task SpeakAsync(ReplyVoice voice, string text, bool keepWarm = false)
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
                    if (voice.Qwen is { } profile)
                    {
                        await StreamAsync(profile, voice.Id, text, ct);
                        return;
                    }
                    foreach (var part in PocketVoice.SpeechParts(text))
                    {
                        ct.ThrowIfCancellationRequested();
                        using var synthesis = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        synthesis.CancelAfter(TimeSpan.FromSeconds(90));
                        var audio = await LocalAsync(voice, part, synthesis.Token);
                        await PlayAsync(audio, ct);
                    }
                }
                finally
                {
                    try { if (!keepWarm || ct.IsCancellationRequested) worker.Dispose(); }
                    finally { output.Release(); }
                }
            }, ct);
            ct.ThrowIfCancellationRequested();
        }
        finally { if (pending == request) pending = null; }
    }

    private async Task StreamAsync(QwenVoice profile, string id, string text, CancellationToken ct)
    {
        var buffer = new BufferedWaveProvider(new WaveFormat(24000, 16, 1)) { BufferDuration = TimeSpan.FromSeconds(8) };
        using var player = new WaveOutEvent { DesiredLatency = 120 };
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        player.PlaybackStopped += (_, e) =>
        {
            if (e.Exception is { } error) finished.TrySetException(error);
            else finished.TrySetResult();
        };
        player.Init(buffer);
        bool playing = false;
        try
        {
            foreach (var part in PocketVoice.SpeechParts(text, 180))
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(100));
                await worker.GenerateAsync(profile, Path.Combine(AppContext.BaseDirectory, "qwen_voice.py"),
                    id, part, async (block, token) =>
                    {
                        while (buffer.BufferedBytes + block.Length > buffer.BufferLength)
                        {
                            if (finished.Task.IsCompleted) throw new IOException("Se interrumpió el audio.");
                            await Task.Delay(40, token);
                        }
                        token.ThrowIfCancellationRequested();
                        buffer.AddSamples(block, 0, block.Length);
                        if (!playing) { player.Play(); playing = true; }
                    }, timeout.Token);
            }
            buffer.ReadFully = false;
            if (playing) await finished.Task.WaitAsync(TimeSpan.FromSeconds(14), ct);
        }
        finally { if (playing) player.Stop(); }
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
    public void Dispose()
    {
        Stop();
        if (!output.Wait(0)) return;
        try { worker.Dispose(); }
        finally { output.Release(); }
    }
}
