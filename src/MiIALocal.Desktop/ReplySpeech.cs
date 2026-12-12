using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Media;
using System.Net.Http.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace MiIALocal.Desktop;

internal sealed record ReplyVoice(string Id, string Label)
{
    public string? Service => Id switch { "jarvis-latino" => "Fish Audio", "tomas" => "Azure Speech", _ => null };
    public string? Requirement => Id switch
    {
        "jarvis-latino" when string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("FISH_API_KEY"))
            => "JARVIS requiere una clave de Fish Audio en FISH_API_KEY.",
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
    private dynamic? speaker;
    private CancellationTokenSource? pending;
    private SoundPlayer? player;
    private MediaPlayer? sample;
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false });

    public static IEnumerable<ReplyVoice> SpanishVoices()
    {
        yield return new("jarvis-latino", "JARVIS · Fish Audio en línea");
        yield return new("tomas", "Tomás · Azure en línea");
        yield return new("claude", "Claude · Piper local");
        foreach (var path in new[] { @"SOFTWARE\Microsoft\Speech_OneCore\Voices\Tokens", @"SOFTWARE\Microsoft\Speech\Voices\Tokens" })
        {
            using var root = Registry.LocalMachine.OpenSubKey(path);
            if (root is null) continue;
            foreach (var key in root.GetSubKeyNames())
            {
                using var attributes = root.OpenSubKey(key + @"\Attributes");
                if (attributes?.GetValue("Language") is not string language
                    || !int.TryParse(language.Split(';')[0], System.Globalization.NumberStyles.HexNumber, null, out var locale)
                    || (locale & 0x3ff) != 10 || locale is 0x040a or 0x0c0a
                    || attributes.GetValue("Name") is not string name) continue;
                var gender = (attributes.GetValue("Gender") as string) switch
                {
                    "Male" => "masculina",
                    "Female" => "femenina",
                    _ => "español"
                };
                var label = name.Replace("Microsoft ", "").Replace(" Desktop", "");
                if (label == "Raul") label = "Raúl";
                yield return new ReplyVoice(root.Name + "\\" + key, $"{label} · {gender}");
            }
        }
    }

    public bool TryPreview(ReplyVoice voice, string root)
    {
        if (voice.Id is not ("jarvis-latino" or "tomas" or "claude")) return false;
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
        if (voice.Service is not null || voice.Id == "claude")
        {
            using var request = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            pending = request;
            try
            {
                var audio = voice.Id == "claude" ? await PiperAsync(text, request.Token)
                    : await CloudAsync(voice, text, request.Token);
                request.Token.ThrowIfCancellationRequested();
                player = new SoundPlayer(new MemoryStream(audio));
                player.Load();
                player.Play();
            }
            finally { if (pending == request) pending = null; }
            return;
        }
        dynamic token = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpObjectToken", true)!)!;
        try
        {
            token.SetId(voice.Id, "", false);
            speaker = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice", true)!)!;
            speaker.Voice = token;
            const int asynchronousPlainText = 1 | 16;
            speaker.Speak(text, asynchronousPlainText);
        }
        finally { Marshal.ReleaseComObject(token); }
    }

    private static async Task<byte[]> CloudAsync(ReplyVoice voice, string text, CancellationToken ct)
    {
        using var request = new HttpRequestMessage { Method = HttpMethod.Post };
        if (voice.Id == "jarvis-latino")
        {
            request.RequestUri = new Uri("https://api.fish.audio/v1/tts");
            request.Headers.Authorization = new("Bearer", Environment.GetEnvironmentVariable("FISH_API_KEY"));
            request.Headers.Add("model", "s3-pro");
            request.Content = JsonContent.Create(new { text, reference_id = "1a846940d4bf4940aeae5091a90deff1", format = "wav" });
        }
        else
        {
            var region = Environment.GetEnvironmentVariable("SPEECH_REGION")!;
            if (!Regex.IsMatch(region, @"\A[a-z0-9]+\z")) throw new InvalidDataException();
            request.RequestUri = new Uri($"https://{region}.tts.speech.microsoft.com/cognitiveservices/v1");
            request.Headers.Add("Ocp-Apim-Subscription-Key", Environment.GetEnvironmentVariable("SPEECH_KEY"));
            request.Headers.Add("X-Microsoft-OutputFormat", "riff-24khz-16bit-mono-pcm");
            request.Headers.UserAgent.ParseAdd("Forja50/1.0");
            var escaped = System.Security.SecurityElement.Escape(text);
            request.Content = new StringContent($"<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='es-AR'><voice name='es-AR-TomasNeural'>{escaped}</voice></speak>", Encoding.UTF8, "application/ssml+xml");
        }
        using var response = await Client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    private static async Task<byte[]> PiperAsync(string text, CancellationToken ct)
    {
        var file = Path.Combine(Path.GetTempPath(), $"forja-{Guid.NewGuid():N}.wav");
        var start = new ProcessStartInfo(ReplyVoice.Piper!)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            StandardInputEncoding = new UTF8Encoding(false),
            ArgumentList = { "-m", ReplyVoice.Model!, "-f", file }
        };
        start.Environment.Remove("FISH_API_KEY");
        start.Environment.Remove("SPEECH_KEY");
        using var process = Process.Start(start) ?? throw new InvalidOperationException();
        try
        {
            await process.StandardInput.WriteLineAsync(text.AsMemory(), ct);
            process.StandardInput.Close();
            await process.WaitForExitAsync(ct);
            if (process.ExitCode != 0) throw new InvalidOperationException();
            return await File.ReadAllBytesAsync(file, ct);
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
        if (speaker is null) return;
        try { speaker.Speak("", 3); }
        catch (COMException) { }
        finally { Marshal.ReleaseComObject(speaker); speaker = null; }
    }
}
