using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.Json;

namespace MiIALocal.Core;

/// <summary>Serial requests from the speech queue. The worker exits on stdin EOF.</summary>
public sealed class QwenVoiceWorker : IDisposable
{
    private Process? worker;

    public async Task GenerateAsync(QwenVoice profile, string script, string voice, string text,
        Func<byte[], CancellationToken, Task> consume, CancellationToken ct)
    {
        if (voice is not (QwenVoice.Deep or QwenVoice.Warm)) throw new ArgumentException(nameof(voice));
        ct.ThrowIfCancellationRequested();
        if (worker is not { HasExited: false })
        {
            Dispose();
            var start = new ProcessStartInfo(profile.Executable)
            {
                WorkingDirectory = profile.Folder, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                ArgumentList = { "-I", "-B", "-u", script }
            };
            start.Environment.Clear();
            start.Environment["SystemRoot"] = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            start.Environment["TEMP"] = Path.GetTempPath();
            start.Environment["TMP"] = Path.GetTempPath();
            worker = Process.Start(start) ?? throw new IOException("No se pudo iniciar Qwen3-TTS.");
            worker.BeginErrorReadLine();
        }
        try
        {
            using var interrupt = ct.Register(static state => Terminate((Process)state!), worker);
            var pipe = worker.StandardOutput.BaseStream;
            var request = JsonSerializer.SerializeToUtf8Bytes(new { voice, text });
            var input = worker.StandardInput.BaseStream;
            await input.WriteAsync(request, ct);
            await input.WriteAsync(new byte[] { 10 }, ct);
            await input.FlushAsync(ct);
            var header = new byte[4];
            var received = false;
            while (true)
            {
                await pipe.ReadExactlyAsync(header, ct);
                int length = BinaryPrimitives.ReadInt32LittleEndian(header);
                if (length == 0 && received) break;
                if (length <= 0 || length > 24 * 1920 * 2 || length % 2 != 0)
                    throw new InvalidDataException("Bloque de audio de Qwen3-TTS inválido.");
                var pcm = new byte[length];
                await pipe.ReadExactlyAsync(pcm, ct);
                await consume(pcm, ct);
                received = true;
            }
        }
        catch { Dispose(); throw; }
    }

    public void Dispose()
    {
        using var process = worker;
        worker = null;
        if (process is null) return;
        Terminate(process);
    }

    private static void Terminate(Process process)
    {
        try { if (!process.HasExited) process.Kill(); }
        catch (InvalidOperationException) when (process.HasExited) { }
    }
}
