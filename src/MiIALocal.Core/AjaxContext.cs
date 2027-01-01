using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace MiIALocal.Core;

public enum AjaxIntent { Chat, Clock, Computer, Web, Private }

public static partial class AjaxContext
{
    private static readonly HttpClient Search = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    }) { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 512 * 1024 };

    internal static string Normalize(string input) => new(input.ToLowerInvariant().Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());

    internal static bool DirectReport(string prompt) =>
        (AjaxMetrics.Requested(Normalize(prompt)) || Regex.IsMatch(Normalize(prompt), @"^/pc\b|\b(procesos?|servicios|cpu|ram|vram|gpu|memoria|procesador)\b")) &&
        !Regex.IsMatch(Normalize(prompt), @"\b(recomenda[a-z]*|aconseja[a-z]*|podria[a-z]*|conviene|optimiza[a-z]*|explica[a-z]*|por que|cerrar|analiza[a-z]*)\b");

    internal static bool IgnoredSources(string answer) => Regex.IsMatch(Normalize(answer),
        @"\b(no (?:tengo|cuento con|dispongo de|poseo) acceso|no puedo (?:acceder|navegar|buscar en internet|consultar (?:la web|internet))|sin acceso a internet|i (?:cannot|can't|don't have access))\b");

    public static AjaxIntent Intent(string question)
    {
        var q = Normalize(question.Trim());
        bool Match(string pattern) => Regex.IsMatch(q, pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        // «Mi equipo» también puede ser un grupo de jugadores. Evitar leer procesos por esa frase sola.
        if (Match(@"\bmi equipo\b") && !Match(@"^/pc\b|\b(pc|windows|computadora|dispositivo|hardware|procesos?|servicios?|cpu|gpu|ram|vram|memoria|discos?|red|temperatura|rendimiento|componentes|programas?|procesador|recursos|almacenamiento|diagnostico|cuello de botella|reloj|hora|fecha|consumo|optimiza\w*|lento|especificaciones)\b"))
            return AjaxIntent.Chat;
        if (Match(@"\b(hora|fecha|reloj)\b.*\b(de|en|marca|tiene) (mi |el )?(dispositivo|equipo|pc|windows|computadora)\b") &&
            !Match(@"\b(cpu|ram|procesos?|vram|gpu)\b")) return AjaxIntent.Clock;
        if (AjaxMetrics.Requested(q) || Match(@"^/pc\b|\b(procesos?|servicios de windows|administrador de tareas|mi (pc|equipo|computadora|ordenador|dispositivo)|mi (cpu|ram|gpu|vram)|memoria libre|consumo de (ram|cpu|gpu|vram))\b") ||
            Match(@"^¿?(?:ram|vram|cpu|gpu)(?: (?:y |e )?(?:ram|vram|cpu|gpu))*[\s?.!]*$") ||
            Match(@"\b(cpu|ram|gpu|vram|procesador|memoria)\b") && Match(@"\b(uso|usando|usa|libre|disponible|tengo|quedan?|gastando|consumiendo|consume|consumen|consumo|ocupando|utilizando|(?:consumid|usad|ocupad|utilizad)[oa])\b"))
            return AjaxIntent.Computer;
        if (Match(@"^(¿\s*)?(que hora es|que hora tienes|que hora tenes|hora( actual| local)?|que (dia|fecha) es( hoy)?|fecha( de hoy)?|hora y fecha|fecha y hora)[\s?.!]*$"))
            return AjaxIntent.Clock;
        if (Match(@"^(?:¿\s*)?(?:me (?:decis|dices|das) |decime |dime )?(?:la )?(?:hora|fecha|que hora es|que dia es)(?: actual| local| de hoy| hoy| ahora)?[\s?.!]*$"))
            return AjaxIntent.Clock;
        if (Match(@"^/local\b|\b(sin (usar )?(internet|web|buscar)|no (busques|uses internet))\b")) return AjaxIntent.Chat;
        if (GameQuestion(q) || Match(@"\b(ultimo parche|notas del parche|version mas nueva|ultima estable|hoy juega|proximo amistoso|cotiza hoy)\b"))
            q = "/web " + q;
        if (Match(@"\b(proxim[oa]s? (partidos?|fecha|encuentros?|carrera)|cuando (vuelve a )?juegan?|contra quien juegan?|a que hora juegan?|cuando (es|sera) el partido|a que hora es el partido|version (actual|estable mas reciente)|ultimo lanzamiento)\b"))
            q = "/web " + q;
        if (!Match(@"^/web\b|\b(busca(me|r)?|investiga|consulta en|averigua|revisa en|noticias|novedades|clima|pronostico|cotizacion|precio actual|cuanto (cuesta|vale|sale)|ultima[s]? (version|versiones|actualizaciones|noticias)|mas reciente|actualmente|en vivo)\b") &&
            !Match(@"\b(que paso|quien gano|como salio|cuanto esta|resultados?|partidos?|dolar|tiempo)\b.*\b(hoy|ayer|esta semana|ahora)\b"))
            return AjaxIntent.Chat;
        if (question.Length > 240 || Match(@"[\\@\r\n]|://|[a-z]:/|\b(secret|token|clave|contrasena|password|api[_ -]?key|credenciales|dni|localhost|privado|privada|mi cuenta|mis archivos|mi correo|historial|mi direccion|mi telefono|mi nombre|mi numero|mi documento|mi contrasena|mis datos|mi carpeta|mis mensajes)\b|\d{8,}|\b[a-z0-9_-]{28,}\b|\d+\.\d+\.\d+\.\d+"))
            return AjaxIntent.Private;
        return AjaxIntent.Web;
    }

    internal static string LocalTime(DateTimeOffset now) =>
        now.ToString("dddd d 'de' MMMM 'de' yyyy, HH:mm:ss 'UTC'zzz", CultureInfo.GetCultureInfo("es-AR"));

    internal sealed record Result(string Title, string Snippet, string Url, DateTime? Published = null);

    internal static async Task<List<Result>> LookupAsync(string question, CancellationToken ct, HttpClient? testClient = null,
        SourceCache? cache = null)
    {
        ct.ThrowIfCancellationRequested();
        var day = DateTime.Today;
        if (Intent(question) != AjaxIntent.Web) return [];
        if (!question.TrimStart().StartsWith("/web", StringComparison.OrdinalIgnoreCase) &&
            cache?.Get(question, day) is { } recent) return recent;
        var hits = await ResearchAsync(question, day, testClient ?? Search, testClient ?? Pages, ct);
        cache?.Remember(question, hits, day);
        return hits;
    }

    private static async Task<List<Result>> SearchAsync(string query, CancellationToken ct, HttpClient client)
    {
        if (query.Length == 0) return [];
        var url = "https://html.duckduckgo.com/html/?q=" + Uri.EscapeDataString(query);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("Forja50/" + ReleaseProfile.Version + " (https://github.com/RecknockT/Forja-50)");
        using var response = await client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadAsStringAsync(ct));
    }

    internal static List<Result> Parse(string html)
    {
        var timeout = TimeSpan.FromMilliseconds(300);
        string Clean(string value, int length)
        {
            var text = WebUtility.HtmlDecode(Regex.Replace(value, "<[^>]*>", " ", RegexOptions.None, timeout));
            text = Regex.Replace(text, @"\s+", " ").Trim();
            return text[..Math.Min(length, text.Length)];
        }
        var results = new List<Result>();
        var anchors = Regex.Matches(html, """<a\b[^>]*class=["']result__(a|snippet)["'][^>]*>(.*?)</a>""",
            RegexOptions.Singleline | RegexOptions.IgnoreCase, timeout);
        string? link = null;
        var title = "";
        foreach (Match anchor in anchors)
        {
            if (anchor.Groups[1].Value == "a")
            {
                link = null;
                var href = Regex.Match(anchor.Value, """href=["']([^"']+)["']""").Groups[1].Value;
                var url = WebUtility.HtmlDecode(href);
                if (url.StartsWith("//")) url = "https:" + url;
                if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) continue;
                if (uri.Host == "duckduckgo.com" && uri.AbsolutePath == "/l/")
                    url = WebUtility.UrlDecode(Regex.Match(uri.Query, @"[?&]uddg=([^&]+)").Groups[1].Value);
                if (url.Length > 600 || !Uri.TryCreate(url, UriKind.Absolute, out uri) ||
                    uri.Scheme != "https" || uri.IsLoopback || uri.UserInfo.Length > 0 || uri.HostNameType != UriHostNameType.Dns) continue;
                if (!AllowedPage(uri)) continue;
                link = uri.AbsoluteUri;
                title = Clean(anchor.Groups[2].Value, 100);
            }
            else if (link != null && title.Length > 0)
            {
                results.Add(new(title, Clean(anchor.Groups[2].Value, 260), link));
                link = null;
                if (results.Count == 4) break;
            }
        }
        return results;
    }
}
