using System.Text.RegularExpressions;
using SkiaSharp;

namespace MiIALocal.Core;

public sealed record AjaxPdfRequest(string Prompt, bool Previous)
{
    public static bool IsNotice(string reply) => Regex.IsMatch(AjaxContext.Normalize(reply.TrimStart()),
        @"^(?:¿|no (?:pude|encontre|tengo acceso|puedo)|el buscador no|la busqueda web esta|la consulta podria|activa vision|las dos lecturas|la lectura del archivo|ya no tengo fuentes)");

    public static AjaxPdfRequest? Parse(string question)
    {
        if (!question.Contains("pdf", StringComparison.OrdinalIgnoreCase)) return null;
        var q = AjaxContext.Normalize(question.Trim()).Trim('¿', '?', '.', '!', ' ');
        bool Match(string pattern) => Regex.IsMatch(q, pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(150));
        if (!Match(@"\bpdf\b") || Match(@"\b(?:sin|no|nunca|evita)\b[^.!?\n]{0,45}\bpdf\b|^(?:(?:como|que es|sabes|se puede)\b|podes (?:leer|generar|crear) (?:un )?pdf$)")) return null;
        if (Match(@"^(?:pasame|mandame|dame|enviame|creame|haceme|genera(?:me)?|arma(?:me)?) (?:un |el )?pdf(?: por favor)?$"))
            return new("", true);
        if (Match(@"^(?:busca|encontra|descarga|abri|lee)(?:me)?\b.*\ben pdf$") &&
            !Match(@"\b(?:pasamelo|mandamelo|enviamelo|damelo|entregamelo)\b")) return null;

        if (Match(@"^(?:por favor[, ]+)?(?:ahora |y )?(?:(?:me )?(?:lo |la )?(?:podes |podrias )?)?(?:(?:pas|mand|envi|export|guard|hac|convert|d)(?:a|e|i|ir|ar|er|as|es)(?:me)?(?:lo|la)?\s+)?(?:(?:esto|eso|todo|(?:la |tu |esa |esta )?(?:ultima )?respuesta(?: anterior)?)\s+)?(?:en|a|como) (?:un )?(?:formato )?pdf(?:[, ]+por favor)?$"))
            return new("", true);
        if (!Match(@"\b(?:en|a|como|formato) (?:un )?(?:formato )?pdf\b|\b(?:genera|crea|arma|prepara|hace|haz|hacer|da|quiero|necesito|envia|manda|pasa|exporta|entrega|escribi)(?:r|s|me|rme)? (?:un |el )?pdf\b|^/pdf\b"))
            return null;
        var prompt = Regex.Replace(question.Trim(), @"(?i)^/pdf\s*|\b(?:(?:pas[aá]|mand[aá]|envi[aá]|entreg[aá]|export[aá]|d[aá])(?:me)?(?:lo|la)\s+)?(?:en|a|como|formato)\s+(?:un\s+)?(?:formato\s+)?pdf\b", "").Trim(' ', ',', '.');
        prompt = Regex.Replace(prompt, @"(?i)\s+y$", "");
        prompt = Regex.Replace(prompt, @"(?i)\b(un|el) pdf\b", "$1 informe");
        prompt = Regex.Replace(prompt, @"(?i)^(genera|crea|arma|prepara|hace|haz|dame|quiero|necesito|escribí)(me)? pdf\b", "$1$2 un informe");
        return new(prompt, prompt.Length == 0);
    }
}

public sealed record AjaxPdfExport(string Name, int Pages, byte[] Bytes)
{
    public void SaveAs(string path)
    {
        if (!string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Elegí un archivo .pdf.");
        var destination = Path.GetFullPath(path);
        var temp = Path.Combine(Path.GetDirectoryName(destination)!, $".{Guid.NewGuid():N}.tmp");
        // Si falla la escritura, mantener intacto el documento anterior.
        var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream) stream.Write(Bytes);
            File.Move(temp, destination, overwrite: true);
        }
        finally { File.Delete(temp); }
    }

    public static AjaxPdfExport Create(string text, IReadOnlyList<Uri>? sources, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(text) || text.Length > 150000)
            throw new InvalidDataException("El contenido está vacío o excede el límite del PDF.");
        using var output = new MemoryStream();
        using var doc = SKDocument.CreatePdf(output);
        using var regular = SKTypeface.FromFamilyName("Segoe UI");
        using var bold = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold);
        using var body = new SKFont(regular, 11.5f);
        using var heading = new SKFont(bold, 15);
        using var label = new SKFont(bold, 10);
        using var ink = new SKPaint { IsAntialias = true };
        var accent = new SKColor(18, 105, 96);
        var dark = new SKColor(32, 38, 53);
        var date = DateTime.Now;
        int page = 0;
        float y = 0;
        SKCanvas canvas = null!;
        void Print(string value, float x, float top, SKFont font, SKColor color)
        {
            ink.Color = color;
            canvas.DrawText(value, x, top, SKTextAlign.Left, font, ink);
        }
        void StartPage()
        {
            if (page > 0) doc.EndPage();
            if (++page > 32) throw new InvalidDataException("El informe supera las 32 páginas.");
            canvas = doc.BeginPage(595, 842);
            canvas.Clear(SKColors.White);
            Print("FORJA   /   AJAX", 46, 43, label, accent);
            Print(date.ToString("dd/MM/yyyy  HH:mm"), 447, 43, label, dark);
            ink.Color = accent;
            canvas.DrawRect(46, 55, 503, 1.4f, ink);
            Print($"Página {page}", 46, 805, label, accent);
            y = 87;
        }
        void Line(string line, bool title = false)
        {
            ct.ThrowIfCancellationRequested();
            if (line.Length == 0) { y += 7; return; }
            var font = title ? heading : body;
            if (title && y > 87) y += 6;
            while (line.Length > 0)
            {
                if (y > (title ? 745 : 770)) StartPage();
                var take = Math.Min(256, line.Length);
                if (char.IsHighSurrogate(line[take - 1])) take--;
                while (take > 0 && font.MeasureText(line[..take]) > 502)
                {
                    take--;
                    if (take > 0 && char.IsHighSurrogate(line[take - 1])) take--;
                }
                if (take == 0) throw new InvalidDataException();
                if (take < line.Length && line.LastIndexOf(' ', take - 1, take) is > 0 and var split)
                    take = split;
                Print(line[..take], 46, y, font, title ? accent : dark);
                y += title ? 23 : 17;
                line = line[take..].TrimStart();
            }
            y += 2;
        }
        StartPage();
        bool code = false;
        foreach (var raw in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = raw.TrimEnd().Replace("\t", "    ");
            if (line.TrimStart().StartsWith("```")) { code = !code; continue; }
            if (code) { Line(line); continue; }
            var title = Regex.IsMatch(line, @"^#{1,6} |^\*\*[^*]+\*\*$");
            line = Regex.Replace(line, @"^#{1,6} ", "");
            line = Regex.Replace(line, @"\*\*([^*]+)\*\*|`([^`]+)`", "$1$2");
            Line(Regex.Replace(line, @"^[-*] ", "• "), title);
        }
        if (sources is { Count: > 0 })
        {
            Line("Fuentes", true);
            for (var i = 0; i < sources.Count; i++) Line($"[{i + 1}] {sources[i].AbsoluteUri}");
        }
        doc.EndPage();
        doc.Close();
        return new($"Ajax-{date:yyyyMMdd-HHmmss}.pdf", page, output.ToArray());
    }
}
