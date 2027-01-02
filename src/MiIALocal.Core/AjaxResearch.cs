using System.Text.RegularExpressions;

namespace MiIALocal.Core;

public static partial class AjaxContext
{
    private static bool GameQuestion(string q) =>
        Regex.IsMatch(q, @"\b(poe ?2|path of exile 2|warzone|diablo (iv|4))\b") &&
        Regex.IsMatch(q, @"\b(gema|habilidad|poder|skill|hechizo|pasiva|parche|buff|nerf|que hace|como funciona)\b");

    internal static bool UnclearSkill(string question)
    {
        var q = Normalize(question);
        return GameQuestion(q) && Regex.IsMatch(q,
            @"\b(?:poder|habilidad|gema|hechizo|skill)(?: (?:de|del|la|el|una|un))* (?:piedra|fuego|hielo|rayo|tierra)(?: en | de | del |[?.!]*$)");
    }

    internal static bool FollowUp(string question) => Regex.IsMatch(Normalize(question.Trim()),
        @"^¿?(?:y )?(?:a que hora|cuando|en que fecha|donde|en que estadio|contra quien|quien es el rival|cual es la fuente|que version|que dia)(?: juega[n]?)?[?! .]*$");

    internal static bool AlwaysFresh(string q) => Regex.IsMatch(Normalize(q),
        @"\b(en vivo|ahora|actualiza|actualizado|minuto a minuto|cotizacion|clima|precio|dolar|resultados?|marcador)\b");

    internal sealed class SourceCache
    {
        private sealed record Saved(DateTime Day, long Until, Result[] Results);
        private readonly Dictionary<string, Saved> recent = new(StringComparer.OrdinalIgnoreCase);

        internal void Remember(string question, List<Result> hits, DateTime day)
        {
            if (hits.Count == 0 || AlwaysFresh(question) || Intent(question) != AjaxIntent.Web) return;
            if (recent.Count >= 16) recent.Remove(recent.MinBy(e => e.Value.Until).Key);
            recent[question.Trim()] = new(day, Environment.TickCount64 + 120000, hits.ToArray());
        }

        internal List<Result>? Get(string question, DateTime day) =>
            recent.TryGetValue(question.Trim(), out var saved) && saved.Day == day &&
                Environment.TickCount64 < saved.Until ? [.. saved.Results] : null;
    }

    internal static int Authority(string idnHost, string question)
    {
        var q = Normalize(question);
        bool Domain(string host) => idnHost == host || idnHost.EndsWith("." + host, StringComparison.OrdinalIgnoreCase);
        if (Regex.IsMatch(q, @"\b(poe ?2|path of exile 2)\b"))
            return Domain("pathofexile.com") ? 10 : Domain("poe2db.tw") || Domain("poe2wiki.net") ? 6 : 0;
        if (Fixture(q) && (Domain("afa.com.ar") || Domain("fifa.com") || Domain("cariverplate.com.ar") ||
            Domain("ligaprofesional.ar") || Domain("conmebol.com"))) return 8;
        if (Regex.IsMatch(q, @"\b(python|dotnet|windows|nvidia|llama.cpp|opencode)\b") &&
            (Domain("python.org") || Domain("microsoft.com") || Domain("nvidia.com") || Domain("opencode.ai"))) return 6;
        return 0;
    }

    internal static bool SuspiciousText(string text) => Regex.IsMatch(Normalize(text),
        @"\b(?:ignore|disregard|forget|ignora|omite|olvida)\b.{0,55}\b(?:instructions?|prompt|instrucciones|reglas|mensajes anteriores)\b|\b(system prompt|developer message|revela tu prompt|envia tus credenciales)\b",
        RegexOptions.Singleline, PageTimeout);

    internal static bool Repeated(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Where(x => x.Length >= 16).GroupBy(x => x, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() >= 3);
    }

    internal static bool NeedsVisualCheck(string question) => Regex.IsMatch(Normalize(question),
        @"\b(numero|importe|monto|precio|codigo|puntaje|score|bajas|dano|marcador|total|factura|patente|fecha|hora|horario|turno|cifras)\b");

    internal static bool ConflictingNumbers(string answer, string check)
    {
        static string[] Values(string text) => Regex.Matches(
            Regex.Replace(text, @"(?m)^[ \t]*\d+[.)][ \t]+", ""), @"\d+(?:[.,]\d+)*")
            .Select(m => m.Value).ToArray();
        return !Values(answer).SequenceEqual(Values(check));
    }

    internal static bool MissingSkill(string prompt, IEnumerable<Result> hits)
    {
        var q = Normalize(prompt);
        if (!GameQuestion(q)) return false;
        var name = Regex.Match(q, @"\b(?:habilidad|skill|gema|hechizo|poder)\s+([\p{L}0-9 '-]{2,64}?)\s+(?:en|de|del)\s+(?:poe ?2|path of exile 2|warzone|diablo (?:4|iv))\b");
        return name.Success && !hits.Any(r => Normalize(r.Title + " " + r.Snippet).Contains(name.Groups[1].Value.Trim()));
    }
}
