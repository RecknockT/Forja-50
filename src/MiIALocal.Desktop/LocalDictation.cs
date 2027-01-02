using MiIALocal.Core;
using NAudio.Wave;
using Whisper.net;
using System.Runtime.InteropServices;

namespace MiIALocal.Desktop;

internal static class LocalDictation
{
    public static async Task<float[]> CaptureAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var turn = new VoiceTurn();
        var done = new TaskCompletionSource<float[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var mic = new WaveIn
        {
            DeviceNumber = -1, WaveFormat = new WaveFormat(VoiceTurn.Rate, 16, 1),
            BufferMilliseconds = 40, NumberOfBuffers = 3
        };
        mic.DataAvailable += (_, e) =>
        {
            if (!done.Task.IsCompleted && turn.Append(MemoryMarshal.Cast<byte, short>(e.Buffer.AsSpan(0, e.BytesRecorded))))
                done.TrySetResult(turn.Finish());
        };
        mic.RecordingStopped += (_, e) => done.TrySetException(e.Exception ??
            new InvalidOperationException("Se interrumpió la captura del micrófono."));
        try
        {
            mic.StartRecording();
            return await done.Task.WaitAsync(TimeSpan.FromSeconds(26), ct);
        }
        finally { mic.StopRecording(); }
    }

    public static Task<string> TranscribeAsync(string modelPath, float[] samples, CancellationToken ct) =>
        Task.Run(async () =>
        {
            if (samples.Length == 0) return "";
            ct.ThrowIfCancellationRequested();
            var threads = VoiceTurn.DictationThreads();
            using var factory = WhisperFactory.FromPath(modelPath, new WhisperFactoryOptions { UseGpu = false, UseFlashAttention = true });
            ct.ThrowIfCancellationRequested();
            // 50 encoder frames per second. Pad short turns without processing 30 s of silence.
            int frames = Math.Clamp((samples.Length + 319) / 320 + 160, 640, 1500);
            var text = await DecodeAsync(frames);
            return frames < 1500 && VoiceTurn.HasRepeatedOpening(text) ? await DecodeAsync(1500) : text;

            async Task<string> DecodeAsync(int context)
            {
                ct.ThrowIfCancellationRequested();
                var builder = factory.CreateBuilder().WithLanguage("es").WithNoContext()
                    .WithThreads(threads);
                if (context < 1500)
                    builder.WithAudioContextSize(context).WithSingleSegment().WithTemperature(0).WithTemperatureInc(0);
                using var decoder = builder.Build();
                var parts = new List<string>();
                await foreach (var segment in decoder.ProcessAsync(samples, ct))
                    parts.Add(segment.Text.Trim());
                return string.Join(" ", parts).Trim();
            }
        }, ct);
}
