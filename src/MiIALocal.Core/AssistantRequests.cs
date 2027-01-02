using System.Text.RegularExpressions;

namespace MiIALocal.Core;

public static class AssistantRequests
{
    public static string? Utility(string prompt)
    {
        var q=AjaxContext.Normalize(prompt.Trim()).TrimEnd('.','!','?');
        return Regex.Match(q,@"^(?:abri|abre|abrime|mostrame|abrir) (?:el |la )?(.+)$").Groups[1].Value switch
        {
            "calculadora" => "calc.exe",
            "bloc de notas" => "notepad.exe",
            "administrador de tareas" => "Taskmgr.exe",
            _ => null
        };
    }

    public static string? Preference(string text)
    {
        text=text.Trim();
        if(text.Length is <6 or >200 || text.Contains('\n') || text.Contains('\r'))return null;
        var q=AjaxContext.Normalize(text);
        if(!Regex.IsMatch(q,@"^(prefiero |me gusta |me llamo |llamame |mi equipo favorito es )") ||
           Regex.IsMatch(q,@"\d{6}|@|https?:|\\|password|contrasena|clave|token|tarjeta|privad|secreto|documento"))return null;
        return text;
    }

    internal static IEnumerable<string> Relevant(IEnumerable<string> notes,string prompt)
    {
        static IEnumerable<string> Terms(string text) =>
            Regex.Matches(AjaxContext.Normalize(text),@"[\p{L}\d]{4,}").Select(m=>m.Value)
                .Where(w=>w is not ("como" or "para" or "esta" or "tengo" or "prefiero" or "cual" or "hace"));
        var words=Terms(prompt).ToHashSet();
        return notes.Reverse().OrderByDescending(note=>Terms(note).Distinct().Count(words.Contains));
    }
}
