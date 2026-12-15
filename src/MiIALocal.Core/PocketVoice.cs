namespace MiIALocal.Core;

public sealed class PocketVoice(AppPaths paths)
{
    public const string PreviewText = "Bienvenido a casa, señor. Todos los sistemas están en línea.";
    public const string SpeakerFile = "giovanni.safetensors";
    private const string Package = "pocket-tts-3.3.0-x86_64-pc-windows-msvc";
    private const string ModelRevision = "4e1e0a3e611c51c0b4ed8174fc10f32a54644303";
    private const string VoiceRevision = "a3055dcb533cf2ec90458008a01e7cef550bae2a";
    internal static readonly DownloadAsset Engine = new("pocket-tts-4.0.1", "Pocket TTS para Windows",
        $"https://github.com/kyutai-labs/pocket-tts/releases/download/v4.0.1/{Package}.zip",
        "98753041f2e65744b989776f87bccb93f1f574a08afe1890c5427ec94cd6309c", Package + ".zip", 7914990);

    private const string Language = "spanish";
    public string Folder => Path.Combine(paths.Runtime, "pocket-voices", Language);
    public string Executable => Path.Combine(paths.Runtime, Engine.Id, Package, "pocket-tts.exe");
    public string Config => Path.Combine(Folder, "voice.yaml");
    public int DownloadMB => (int)Math.Ceiling(((File.Exists(Executable) ? 0 : Engine.Bytes!.Value)
        + Files.Where(asset => !Present(asset)).Sum(asset => asset.Bytes!.Value)) / 1_000_000d);

    private DownloadAsset Asset(string revision, string file, string hash, long size) =>
        new($"pocket-{Language}-{Path.GetFileName(file)}", $"Pocket TTS · {Path.GetFileName(file)}",
            $"https://huggingface.co/kyutai/pocket-tts-without-voice-cloning/resolve/{revision}/languages/{Language}/{file}",
            hash, Path.GetFileName(file), size);

    internal DownloadAsset[] Files =>
    [
        new($"pocket-{Language}-config", "Configuración de voz",
            $"https://raw.githubusercontent.com/kyutai-labs/pocket-tts/v4.0.1/pocket_tts/config/{Language}.yaml",
            "d1eac81523df1178c9c99dd311e49126cb7e55c02f198162bb90600b48efbf26",
            "original.yaml", 1565),
        Asset(ModelRevision, "tokenizer.json", "9ade09bbdc64ab2b59952b90773fa0890b780ece4fd5aef0d36a00c6ad5f0531", 246610),
        Asset("1e08e6a23401048648a9fdcfde2f89348215c2a7", "model.safetensors", "c4988ff376692f2ab1e85b17350755b08f16e49c0b5f0de8b271efa9abd71de7", 219029196),
        Asset(VoiceRevision, "embeddings/" + SpeakerFile, "3f4b9e1779eeb65311494e6571a024725d8e2027ebd43b4dc924c11f347b86be", 4130608)
    ];

    private bool Present(DownloadAsset asset) =>
        new FileInfo(Path.Combine(Folder, asset.FileName)) is { Exists: true } file && file.Length == asset.Bytes;
    public bool Ready => File.Exists(Executable) && File.Exists(Config) && Files.All(Present);

    public static IEnumerable<string> SpeechParts(string text, int limit = 480)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 2);
        for (int start = 0; start < text.Length;)
        {
            int end = Math.Min(start + limit, text.Length);
            if (end < text.Length)
            {
                int space = -1;
                for (int i = end; i > start + limit / 2; i--)
                {
                    if (!char.IsWhiteSpace(text[i])) continue;
                    if (space < 0) space = i;
                    if (text[i] == '\n' || text[i - 1] is '.' or '?' or '!')
                    {
                        space = i;
                        break;
                    }
                }
                if (space >= 0) end = space;
                else if (char.IsHighSurrogate(text[end - 1])) end--;
            }
            var part = text[start..end].Trim();
            if (part.Length > 0) yield return part;
            start = end;
        }
    }

    public void ApplyStyle(byte[] wav)
    {
        // Native Pocket TTS emits mono PCM16 at 24 kHz. Leave other formats untouched.
        if (wav.Length < 46 || !wav.AsSpan(0, 4).SequenceEqual("RIFF"u8)
            || !wav.AsSpan(36, 4).SequenceEqual("data"u8) || BitConverter.ToInt32(wav, 20) != 0x10001
            || BitConverter.ToInt32(wav, 24) != 24000 || BitConverter.ToInt16(wav, 34) != 16) return;
        var pcm = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(wav.AsSpan(44));
        double bass = 0, mid = 0;
        for (int i = 0; i < pcm.Length; i++)
        {
            double input = pcm[i];
            bass += 0.048 * (input - bass);
            mid += 0.29 * (input - mid);
            // Moderate ring modulation and two short reflections.
            double carrier = Math.Sin(2 * Math.PI * 74 * i / 24000);
            double sample = (input - 0.68 * bass + 0.28 * (mid - bass)) * (0.84 + 0.34 * carrier);
            if (i >= 143) sample += 0.22 * pcm[i - 143];
            if (i >= 503) sample += 0.12 * pcm[i - 503];
            pcm[i] = (short)Math.Clamp(sample, short.MinValue, short.MaxValue);
        }
    }

    internal void Configure()
    {
        var lines = File.ReadAllLines(Path.Combine(Folder, "original.yaml"))
            .Where(line => !line.StartsWith("weights_path_without_voice_cloning:", StringComparison.Ordinal))
            .Select(line => line.StartsWith("weights_path:", StringComparison.Ordinal) ? "weights_path: model.safetensors"
                : line.TrimStart().StartsWith("tokenizer_path:", StringComparison.Ordinal) ? "    tokenizer_path: tokenizer.json" : line);
        var yaml = string.Join("\n", lines);
        if (yaml.Contains("hf://")) throw new InvalidDataException("La configuración de Pocket TTS requiere archivos externos.");
        AppPaths.AtomicWrite(Config, yaml);
    }
}
