namespace MiIALocal.Core;

public sealed class VoiceConversation
{
    public bool Active { get; private set; }
    public bool Waiting { get; private set; }
    private string? session;

    public void Start(string? current)
    {
        session = current;
        Active = true;
        Waiting = false;
    }

    public void Stop()
    {
        Active = Waiting = false;
        session = null;
    }

    // A new chat gets its session ID only after the first submission.
    public bool Submitted(string? current)
    {
        if (!Active || Waiting || (session != null && session != current)) return false;
        session = current;
        Waiting = true;
        return true;
    }

    public bool AcceptSession(string? current)
    {
        if (Waiting && session == null) session = current;
        return session == current;
    }

    public bool FinishPlayback(string current)
    {
        if (!Active || !Waiting || current != session) return false;
        Waiting = false;
        return true;
    }
}

public sealed class VoiceTurn
{
    public static int DictationThreads() => ThreadBudget(Environment.ProcessorCount, GromiGame.Game() != 0);
    internal static int ThreadBudget(int processors, bool gaming) => Math.Clamp(processors / 2, 1, gaming ? 2 : 8);
    public static readonly DownloadAsset Model = new("whisper-turbo-q5", "Whisper Large v3 Turbo",
        "https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-large-v3-turbo-q5_0.bin",
        "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2", "ggml-large-v3-turbo-q5_0.bin", 574041195);
    public static string ModelPath(AppPaths paths) => Path.Combine(paths.Runtime, "whisper", Model.FileName);
    public const int Rate = 16000;
    private readonly float[] samples = new float[Rate * 25];
    private int count, voiced, lastVoice;

    // Input is mono PCM16 in 40 ms blocks. A pause between sentences is allowed.
    public bool Append(ReadOnlySpan<short> block)
    {
        block = block[..Math.Min(block.Length, samples.Length - count)];
        double energy = 0;
        foreach (var value in block)
        {
            samples[count++] = value / 32768f;
            energy += value * (double)value;
        }
        if (energy > 220 * 220 * (double)block.Length)
        {
            voiced += block.Length;
            lastVoice = count;
        }
        else if (count - lastVoice >= Rate && voiced < Rate / 5)
            voiced = 0;
        return count == samples.Length || (voiced >= Rate / 5 ? count - lastVoice >= Rate * 2 : count >= Rate * 8);
    }

    public float[] Finish() => voiced < Rate / 5 ? [] : samples[..Math.Min(count, lastVoice + Rate / 4)];

    public static bool HasRepeatedOpening(string text)
    {
        var words = text.Split([' ', '\t', '\n', '\r', ',', '.', '?', '!', '¡', '¿'], StringSplitOptions.RemoveEmptyEntries);
        for (int length = 3; length <= words.Length / 2; length++)
            if (words.Take(length).SequenceEqual(words.TakeLast(length), StringComparer.OrdinalIgnoreCase))
                return true;
        return false;
    }
}
