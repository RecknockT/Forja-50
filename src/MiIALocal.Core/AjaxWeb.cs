using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace MiIALocal.Core;

public static partial class AjaxContext
{
    // Validar la dirección que recibe el socket, sin una segunda resolución DNS.
    private static readonly HttpClient Pages = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseCookies = false, UseProxy = false,
        AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        ConnectCallback = async (context, ct) =>
        {
            var endpoint = context.DnsEndPoint;
            var addresses = await Dns.GetHostAddressesAsync(endpoint.Host, AddressFamily.InterNetwork, ct);
            foreach (var ip in addresses.Where(PublicAddress))
            {
                var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                try
                {
                    await socket.ConnectAsync(ip, endpoint.Port, ct);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch (SocketException) { socket.Dispose(); }
                catch { socket.Dispose(); throw; }
            }
            throw new HttpRequestException("Destino no disponible.");
        }
    }) { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = 1536 * 1024 };

    internal static bool PublicAddress(IPAddress ip)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
        var a = ip.GetAddressBytes();
        return a[0] is not (0 or 10 or 127 or >= 224) &&
            !(a[0] == 100 && a[1] is >= 64 and <= 127) &&
            !(a[0] == 169 && a[1] == 254) && !(a[0] == 172 && a[1] is >= 16 and <= 31) &&
            !(a[0] == 192 && (a[1] == 168 || a[1] == 0 && a[2] is 0 or 2 || a[1] == 88 && a[2] == 99)) &&
            !(a[0] == 198 && (a[1] is 18 or 19 || a[1] == 51 && a[2] == 100)) &&
            !(a[0] == 203 && a[1] == 0 && a[2] == 113);
    }

    internal static bool AllowedPage(Uri uri) => uri.Scheme == "https" && uri.IsDefaultPort &&
        uri.UserInfo.Length == 0 && uri.HostNameType == UriHostNameType.Dns && !uri.IsLoopback &&
        uri.IdnHost.Contains('.') && !Regex.IsMatch(uri.IdnHost, @"\.(local|internal|localhost|lan|home|arpa|onion)\.?$", RegexOptions.IgnoreCase);

    private static readonly TimeSpan PageTimeout = TimeSpan.FromMilliseconds(180);
    private static readonly Regex News = new(@"\b(noticias|novedades|hoy|recientes|actualidad)\b", RegexOptions.IgnoreCase, PageTimeout);

    internal static DateTime? PublishedDate(string html)
    {
        var match = Regex.Match(html, """(?:article:published_time|datePublished)["']\s*(?:content\s*=\s*|:\s*)["'](\d{4}-\d{2}-\d{2})""",
            RegexOptions.IgnoreCase, PageTimeout);
        return match.Success && DateTime.TryParseExact(match.Groups[1].Value, "yyyy-MM-dd",
            System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date) ? date : null;
    }

    internal static string[] Questions(string prompt)
    {
        if (Intent(prompt) != AjaxIntent.Web) return [prompt];
        var parts = Regex.Split(prompt, @"(?<=\?)\s+(?:y\s+)?(?=¿?\w)", RegexOptions.IgnoreCase);
        if (parts.Length == 2 && parts.All(p => Intent(p) == AjaxIntent.Web)) return parts;
        var teams = Regex.Match(prompt, @"^¿?(?:cu[aá]ndo juegan|cu[aá]ndo son los pr[oó]ximos partidos de) ([\p{L} .-]+?) y (?:de )?([\p{L} .-]+?)\??$", RegexOptions.IgnoreCase);
        return teams.Success ? [$"¿Cuándo juega {teams.Groups[1].Value}?", $"¿Cuándo juega {teams.Groups[2].Value}?"] : [prompt];
    }

    private static readonly Regex MatchDay = new(@"\b(?:[0-3]?\d\s+(?:de\s+)?(?:enero|febrero|marzo|abril|mayo|junio|julio|agosto|septiembre|octubre|noviembre|diciembre)|\d{1,2}/\d{1,2}/20\d\d|20\d\d-\d\d-\d\d)\b", RegexOptions.IgnoreCase, PageTimeout);
    internal static bool MismatchedCitation(string answer, IReadOnlyList<string> evidence)
    {
        foreach (var line in Regex.Split(answer, @"\r?\n|(?<=[.!?])\s+(?!\[)", RegexOptions.None, PageTimeout))
        {
            var cited = new List<string>();
            foreach (Match match in Regex.Matches(line, @"\[(\d+)\]", RegexOptions.None, PageTimeout))
            {
                if (!int.TryParse(match.Groups[1].Value, out var index) || index < 1 || index > evidence.Count) return true;
                cited.Add(evidence[index-1]);
            }
            if (cited.Count > 0 && Unsupported(line, string.Join("\n", cited), evidence.Count)) return true;
        }
        return false;
    }

    internal static bool ConflictingKickoff(IEnumerable<Result> hits)
    {
        // Compare only the same explicitly named fixture, date and local time zone.
        var seen = new Dictionary<string,(string Host,string Hour)>();
        foreach (var hit in hits)
        {
            var text = Normalize(hit.Title + " " + hit.Snippet);
            var fixture = Regex.Match(text, @"\b([\p{L}]+)\s+(?:vs\.?|contra)\s+([\p{L}]+)\b", RegexOptions.None, PageTimeout);
            var dates = MatchDay.Matches(text);
            var times = Regex.Matches(text, @"\b([01]?\d|2[0-3]):([0-5]\d)\s*(?:hs?\.?\s*)?(?:\(?hora argentina|art\b|argentina\b)", RegexOptions.None, PageTimeout);
            if (!fixture.Success || dates.Count != 1 || times.Count != 1) continue;
            var key = fixture.Groups[1].Value+" "+fixture.Groups[2].Value+" "+dates[0].Value.Replace(" de "," ");
            var hour = times[0].Groups[1].Value.PadLeft(2,'0')+":"+times[0].Groups[2].Value;
            var host = new Uri(hit.Url).IdnHost;
            if (seen.TryGetValue(key,out var prior) && prior.Host != host && prior.Hour != hour) return true;
            seen[key]=(host,hour);
        }
        return false;
    }

    internal static bool Unsupported(string answer, string evidence, int sourceCount)
    {
        var normalized = Normalize(answer.Replace("*", ""));
        var facts = Normalize(evidence);
        if (Regex.IsMatch(normalized, @"https?://", RegexOptions.IgnoreCase, PageTimeout)) return true;
        foreach (Match citation in Regex.Matches(normalized, @"\[(\d+)\]", RegexOptions.None, PageTimeout))
            if (!int.TryParse(citation.Groups[1].Value, out var index) || index < 1 || index > sourceCount) return true;
        var days = MatchDay.Matches(facts).Select(m => m.Value.Replace(" de ", " ")).ToHashSet();
        foreach (Match day in MatchDay.Matches(normalized))
            if (!days.Contains(day.Value.Replace(" de ", " "))) return true;
        foreach (Match number in Regex.Matches(normalized, @"\b(?:20\d\d|\d+\.\d+\.\d+|\d{1,2}[:.]\d{2})\b", RegexOptions.None, PageTimeout))
        {
            var literal = Regex.Escape(number.Value);
            if (Regex.IsMatch(number.Value, @"^\d{1,2}[:.]\d{2}$"))
                literal = literal.Replace(@"\.", ":").Replace(":", "[:.]");
            if (!Regex.IsMatch(facts, $@"\b{literal}\b", RegexOptions.None, PageTimeout)) return true;
        }
        return false;
    }
    internal static bool Fixture(string q) => Regex.IsMatch(Normalize(q),
        @"\b(proxim[oa]s? (partidos?|encuentros?)|cuando (vuelve a )?juegan?|contra quien juegan?|a que hora juegan?|cuando (es|sera) el partido|a que hora es el partido)\b");

    private static string Refine(string query, DateTime date)
    {
        var year = date.Year;
        if (Fixture(query))
        {
            var team = Regex.Replace(Normalize(query), @"^.*?\b(?:partidos?|encuentros?|juegan?)\s+(?:de |del )?(?:la |el )?", "").Trim(' ', '?', '¿', '.', '!');
            if (team.Length == 0) team = query;
            if (!Regex.IsMatch(team, @"\b(oficial|liga|copa|mundial|eliminatorias|torneo)\b"))
            {
                if (team.Contains("seleccion")) return $"{team} próximo amistoso {year} fecha rival confirmada";
                if (date.Month == 1) return $"{team} primer partido amistoso {year} confirmado fecha hora";
            }
            var month = date.ToString("MMMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("es-AR"));
            return $"{team} próximo partido {month} fecha hora rival calendario";
        }
        var terms = Regex.Replace(query, @"[¿?¡!]", " ").Trim();
        if (GameQuestion(Normalize(query)) && Regex.IsMatch(Normalize(query), @"\b(poe ?2|path of exile 2)\b"))
            return Regex.Replace(terms, @"(?i)\b(poe ?2|path of exile 2|qué hace|como funciona|cómo funciona|la habilidad|en)\b", " ").Trim() +
                " Path of Exile 2 skill gem poe2db";
        if (News.IsMatch(query) && !Regex.IsMatch(query, @"\b(?:19|20)\d\d\b"))
        {
            var culture = System.Globalization.CultureInfo.GetCultureInfo("es-AR");
            var recent = date.Day < 8 ? date.AddDays(-7) : date;
            return $"{terms} últimas novedades {recent.ToString("MMMM yyyy", culture)}";
        }
        var suffix = Regex.IsMatch(Normalize(query), @"\b(version|actualizacion|lanzamiento)\b") ? "sitio oficial release" : "fuentes oficiales";
        return Regex.IsMatch(query, @"\b(?:19|20)\d\d\b") ? $"{terms} {suffix}" : $"{terms} {suffix} {year}";
    }

    internal static bool PastFixture(Result hit, DateTime today)
    {
        // Una nota puede decir "próximo" y omitir el año del partido.
        var text = Normalize(hit.Title + " " + hit.Snippet);
        var anchor = hit.Published ?? today;
        var culture = System.Globalization.CultureInfo.GetCultureInfo("es-AR");
        var found = false;
        foreach (Match match in MatchDay.Matches(text))
        {
            var value = match.Value.Replace(" de ", " ");
            if (value.Contains('/') || value.Contains('-'))
            {
                if (!DateTime.TryParseExact(value, ["d/M/yyyy", "yyyy-MM-dd"], culture,
                    System.Globalization.DateTimeStyles.None, out var full)) continue;
                if (full >= today.Date) return false;
            }
            else
            {
                var suffix = Regex.Match(text[(match.Index + match.Length)..], @"^\s+(?:del?\s+)?(20\d\d)\b");
                var year = suffix.Success ? int.Parse(suffix.Groups[1].Value) : anchor.Year;
                if (!DateTime.TryParseExact($"{value} {year}", "d MMMM yyyy", culture,
                    System.Globalization.DateTimeStyles.None, out var day)) continue;
                if (!suffix.Success && day < anchor.AddMonths(-6)) day = day.AddYears(1);
                if (day >= today.Date) return false;
            }
            found = true;
        }
        return found;
    }

    private static int Rank(string text, string[] terms, DateTime date, bool fixture)
    {
        var clean = Normalize(text);
        var score = terms.Count(t => clean.Contains(t)) * 2;
        if (clean.Contains(date.Year.ToString())) score += 4;
        else if (Regex.IsMatch(clean, @"\b20\d\d\b") && !clean.Contains((date.Year + 1).ToString())) score -= 5;
        if (MatchDay.IsMatch(clean)) score += fixture ? 6 : 1;
        if (fixture && Regex.IsMatch(clean, @"\b(amistoso|enfrentara|rival|jugara|confirmado|estadio|fecha fifa|cuadrangular|ventana fifa)\b")) score += 3;
        if (fixture && Regex.IsMatch(clean, @"\b\d{1,2}[:.]\d\d\b")) score += 2;
        return score;
    }

    internal static string Extract(string html, string[] terms, DateTime date, bool fixture)
    {
        var flags = RegexOptions.IgnoreCase | RegexOptions.Singleline;
        html = Regex.Replace(html, @"<!--.*?-->|<(script|style|svg|noscript|nav|footer|template|iframe)\b[^>]*>.*?</\1\s*>", " ", flags, PageTimeout);
        var article = Regex.Match(html, @"<article\b[^>]*>(.*?)</article\s*>", flags, PageTimeout);
        if (article.Success && article.Groups[1].Length > 400) html = article.Groups[1].Value;
        html = Regex.Replace(html, @"</(?:p|li|h[1-6]|tr|div|section)>|<br\s*/?>", "\n", flags, PageTimeout);
        var text = WebUtility.HtmlDecode(Regex.Replace(html, @"<[^>]*>", " ", flags, PageTimeout));
        var blocks = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(x => x.Length >= 30).Take(500)
            .Select(x => Regex.Replace(x[..Math.Min(x.Length, 1200)], @"\s+", " ").Trim())
            .Where(x => x.Length >= 30 && !SuspiciousText(x) && !Regex.IsMatch(x, @"(?i)cookies|suscribite|iniciar sesi[oó]n|política de privacidad"))
            .Distinct().Select(x => (Text: x, Score: Rank(x, terms, date, fixture)))
            .Where(x => x.Score > 0 && (!fixture || x.Score >= 3))
            .OrderByDescending(x => x.Score).Take(3);
        return string.Join(" ", blocks.Select(x => x.Text[..Math.Min(x.Text.Length, 235)]));
    }

    private static bool Recoverable(Exception e) => e is HttpRequestException or IOException or OperationCanceledException or
        RegexMatchTimeoutException or InvalidOperationException or ArgumentException;

    private static async Task<Result> ReadPage(Result item, HttpClient pages, string[] terms, DateTime date, bool fixture, CancellationToken ct)
    {
        try
        {
            var url = new Uri(item.Url);
            if (!AllowedPage(url)) return item;
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd("Forja50/" + ReleaseProfile.Version);
            request.Headers.Accept.ParseAdd("text/html");
            using var response = await pages.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType is not ("text/html" or "text/plain" or "application/xhtml+xml")) return item;
            var html = await response.Content.ReadAsStringAsync(ct);
            var body = Extract(html, terms, date, fixture);
            return item with { Snippet = body.Length == 0 ? item.Snippet : item.Snippet + "\n" + body, Published = PublishedDate(html) };
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && Recoverable(ex)) { return item; }
    }

    internal static async Task<List<Result>> ResearchAsync(string question, DateTime date, HttpClient search, HttpClient pages, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (Intent(question) != AjaxIntent.Web) return [];
        var query = Regex.Replace(question.Trim(), @"^(?:/web|busc[aá](?:me)?|investig[aá]|averigu[aá])\s+(?:(?:en|por) (?:la )?(?:web|internet)\s+)?", "", RegexOptions.IgnoreCase).Trim();
        if (query.Length == 0) return [];
        var fixture = Fixture(query);
        var terms = Regex.Matches(Normalize(query), @"[a-z0-9]{3,}").Select(m => m.Value)
            .Where(x => x is not ("cuando" or "como" or "que" or "los" or "las" or "del" or "una" or "juega" or "proximo" or "partido")).Distinct().Take(12).ToArray();
        var current = !Regex.IsMatch(query, @"\b(?:19|20)\d\d\b");
        var news = current && News.IsMatch(query);
        int Score(Result r)
        {
            var score = Rank(r.Title + " " + r.Snippet, terms, date, fixture) + Authority(Host(r), query);
            if (!current || r.Published == null) return score;
            var days = (date - r.Published.Value).Days;
            return score + (days switch { < -1 => -10, <= 7 => 9, <= 31 => 5, > 180 => -10, _ => 0 });
        }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(18));
        var all = new List<Result>();
        var successfulSearch = false;
        string Host(Result r) => Regex.Replace(new Uri(r.Url).IdnHost, @"^www\.", "");
        async Task<List<Result>?> TrySearch(string q)
        {
            try { return await SearchAsync(q, deadline.Token, search); }
            catch (Exception ex) when (!ct.IsCancellationRequested && Recoverable(ex)) { return null; }
        }
        var first = TrySearch(query);
        var refined = Refine(query, date);
        var parallel = fixture || GameQuestion(Normalize(query));
        var second = parallel && query != refined ? TrySearch(refined) : null;
        var pending = new List<Task<Result>>();
        foreach (var q in new[] { query, refined }.Distinct())
        {
            if (deadline.IsCancellationRequested) break;
            try
            {
                var found = await (q == query ? first : second ?? TrySearch(q));
                if (found == null) continue;
                successfulSearch = true;
                var candidates = found.Where(r => !SuspiciousText(r.Title + " " + r.Snippet))
                    .ExceptBy(all.Select(r => r.Url), r => r.Url).OrderByDescending(Score)
                    .DistinctBy(Host).Take(3).ToList();
                if (parallel)
                {
                    all.AddRange(candidates);
                    pending.AddRange(candidates.Select(r => ReadPage(r, pages, terms, date, fixture, deadline.Token)));
                    continue;
                }
                all.AddRange(await Task.WhenAll(candidates.Select(r => ReadPage(r, pages, terms, date, fixture, deadline.Token))));
                if (all.Count(r => r.Snippet.Length >= 120 && Score(r) > 0 &&
                    (!news || r.Published >= date.AddDays(-7))) >= 2) break;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && Recoverable(ex)) { }
        }
        if (pending.Count > 0)
        {
            try { all = (await Task.WhenAll(pending)).ToList(); }
            catch (Exception ex) when (!ct.IsCancellationRequested && Recoverable(ex))
            {
                for (int i = 0; i < pending.Count; i++)
                    if (pending[i].IsCompletedSuccessfully) all[i] = pending[i].Result;
            }
        }
        ct.ThrowIfCancellationRequested();
        if (!successfulSearch) throw new HttpRequestException("Sin conexión con el buscador.");
        if (fixture && current) all.RemoveAll(r => PastFixture(r, date));
        var ranked = all.OrderByDescending(Score).DistinctBy(Host).ToList();
        if (fixture && current && ranked.Count(r => r.Snippet.Contains(date.Year.ToString())) >= 2)
            ranked.RemoveAll(r => !r.Snippet.Contains(date.Year.ToString()) && r.Title.Contains((date.Year - 1).ToString()));
        return ranked.Take(4).ToList();
    }
}
