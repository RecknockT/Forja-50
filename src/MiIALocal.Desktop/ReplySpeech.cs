using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;
using MiIALocal.Core;
using System.Diagnostics;
using System.Media;

namespace MiIALocal.Desktop;

internal sealed record ReplyVoice(string Id, string Label, PocketVoice? Pocket = null)
{
    public string? Service => Id == "tomas" ? "Azure Speech" : null;
    public string? Requirement => Id switch
    {
        _ when Pocket is { Ready: false } => $"Pulsá Probar voz para preparar JARVIS (aprox. {Pocket.DownloadMB} MB).",
        "tomas" when string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SPEECH_KEY"))
            || !Regex.IsMatch(Environment.GetEnvironmentVariable("SPEECH_REGION") ?? "", @"\A[a-z0-9]+\z")
            => "Tomás requiere SPEECH_KEY y SPEECH_REGION de Azure Speech.",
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
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false });

    public bool TryPreview(ReplyVoice voice, string root)
    {
        if (voice.Id is not ("tomas" or "claude")) return false;
        var file = Path.Combine(root, "muestras", voice.Id + (voice.Id == "tomas" ? ".wav" : ".mp3"));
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
            var audio = voice.Service is not null ? await AzureAsync(text, request.Token)
                : await LocalAsync(voice.Pocket, text, request.Token);
            request.Token.ThrowIfCancellationRequested();
            player = new SoundPlayer(new MemoryStream(audio));
            player.Load();
            await Task.Run(player.PlaySync);
            request.Token.ThrowIfCancellationRequested();
        }
        finally { if (pending == request) pending = null; }
    }

    private static async Task<byte[]> AzureAsync(string text, CancellationToken ct)
    {
        using var request = new HttpRequestMessage { Method = HttpMethod.Post };
        var region = Environment.GetEnvironmentVariable("SPEECH_REGION")!;
        if (!Regex.IsMatch(region, @"\A[a-z0-9]+\z")) throw new InvalidDataException();
        request.RequestUri = new Uri($"https://{region}.tts.speech.microsoft.com/cognitiveservices/v1");
        request.Headers.Add("Ocp-Apim-Subscription-Key", Environment.GetEnvironmentVariable("SPEECH_KEY"));
        request.Headers.Add("X-Microsoft-OutputFormat", "riff-24khz-16bit-mono-pcm");
        request.Headers.UserAgent.ParseAdd("Forja50/1.0");
        var escaped = System.Security.SecurityElement.Escape(text);
        request.Content = new StringContent($"<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='es-AR'><voice name='es-AR-TomasNeural'>{escaped}</voice></speak>", Encoding.UTF8, "application/ssml+xml");
        using var response = await Client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(ct);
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
