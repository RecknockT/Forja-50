using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace MiIALocal.Desktop;

internal sealed record ReplyVoice(string Id, string Label)
{
    public override string ToString() => Label;
}

internal sealed class ReplySpeech : IDisposable
{
    private dynamic? speaker;

    public static IEnumerable<ReplyVoice> SpanishVoices()
    {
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

    public void Speak(ReplyVoice voice, string text)
    {
        Dispose();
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

    public void Dispose()
    {
        if (speaker is null) return;
        try { speaker.Speak("", 3); }
        catch (COMException) { }
        finally { Marshal.ReleaseComObject(speaker); speaker = null; }
    }
}
