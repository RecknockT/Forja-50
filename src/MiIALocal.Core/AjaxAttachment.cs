using System.IO.Compression;
using System.Text;
using System.Xml;

namespace MiIALocal.Core;

public sealed record AjaxAttachment(string Name, string? Text, byte[]? Image)
{
    internal IReadOnlyList<AjaxPdfPage>? Pages { get; init; }
    public bool IsPdf => Pages != null;
    public bool NeedsVision => Image != null || Pages?.Any(p => p.Image != null) == true;

    public static AjaxAttachment ReadDocument(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        using var input = File.OpenRead(path);
        if (extension == ".pdf") return AjaxPdf.Read(input, Path.GetFileName(path));
        if (input.Length is 0 or > 8388608) throw new InvalidDataException("Elegí un archivo de hasta 8 MiB.");
        string text;
        if (extension == ".docx")
        {
            using var zip = new ZipArchive(input, ZipArchiveMode.Read);
            var entry = zip.GetEntry("word/document.xml");
            if (entry == null || entry.Length > 4194304) throw new InvalidDataException("El documento es demasiado grande o no es un DOCX válido.");
            using var xml = XmlReader.Create(entry.Open(), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4194304, CloseInput = true
            });
            var result = new StringBuilder();
            while (result.Length < 5200 && xml.Read())
            {
                if (xml.NodeType == XmlNodeType.Text) result.Append(xml.Value);
                if (xml.NodeType == XmlNodeType.EndElement && xml.LocalName == "p") result.AppendLine();
            }
            text = result.ToString();
        }
        else if (extension is ".txt" or ".md" or ".csv" or ".json" or ".log" or ".xml" or ".cs" or ".js" or ".ts" or ".py" or ".html" or ".css" or ".yaml" or ".yml")
        {
            using var reader = new StreamReader(input, new UTF8Encoding(false, true), true);
            var buffer = new char[5200];
            text = new string(buffer, 0, reader.ReadBlock(buffer, 0, buffer.Length));
        }
        else throw new InvalidDataException("Elegí una imagen, un PDF, un DOCX o un archivo de texto.");
        if (string.IsNullOrWhiteSpace(text) || text.Contains('\0')) throw new InvalidDataException("No encontré texto legible.");
        return new(Path.GetFileName(path), text, null);
    }

    internal static string Excerpt(string text, int budget)
    {
        if (Encoding.UTF8.GetByteCount(text) <= budget) return text;
        var bytes = new byte[Math.Max(0, budget)];
        Encoding.UTF8.GetEncoder().Convert(text, bytes, true, out var used, out _, out _);
        return text[..used] + "\n[Extracto parcial]";
    }
}
