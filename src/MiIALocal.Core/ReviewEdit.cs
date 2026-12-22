using System.Text;
using System.Text.RegularExpressions;

namespace MiIALocal.Core;

// Only reverse complete, contextual text hunks. Never check out a whole working tree.
public static class ReviewEdit
{
    public static string Resolve(string directory, string file)
    {
        var root = Path.GetFullPath(directory);
        var parts = file.Split('/', '\\');
        if (Path.IsPathRooted(file) || parts.Any(p => p is "" or "." or ".." || p.Contains(':')
            || p.TrimEnd(' ', '.').Length != p.Length || p.Equals(".git", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Ruta fuera del proyecto.");
        foreach (var part in parts)
        {
            root = Path.Combine(root, part);
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("No se deshacen cambios a través de enlaces.");
        }
        if (new FileInfo(root).Length > 4_000_000) throw new InvalidDataException("El archivo es demasiado grande.");
        return root;
    }

    public static string Reverse(string current, string patch)
    {
        static InvalidDataException Conflict() => new("La edición no coincide con el archivo actual o está incompleta. Revisá el diff manualmente.");
        if (current.Contains('\0') || patch.Length > 2_000_000) throw Conflict();
        var newline = current.Contains("\r\n") ? "\r\n" : "\n";
        var normalized = current.Replace(newline, "\n");
        if (normalized.Contains('\r') || newline == "\r\n" && current.Replace("\r\n", "").Contains('\n')) throw Conflict();
        var ends = normalized.EndsWith('\n');
        var lines = normalized.Split('\n').ToList();
        if (ends || normalized.Length == 0) lines.RemoveAt(lines.Count - 1);
        var diff = patch.Replace("\r\n", "\n").Split('\n');
        var i = Array.FindIndex(diff, line => line.StartsWith("@@ ", StringComparison.Ordinal));
        if (i < 0) throw Conflict();
        var offset = 0;
        var boundary = 0;
        while (i < diff.Length && diff[i] != "")
        {
            var match = Regex.Match(diff[i++], @"^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@");
            if (!match.Success) throw Conflict();
            int N(int group) => match.Groups[group].Success ? int.Parse(match.Groups[group].Value) : 1;
            var before = new List<string>();
            var after = new List<string>();
            var at = checked(N(3) - (N(4) == 0 ? 0 : 1) + offset);
            bool oldEnd = true, newEnd = true;
            char prev = ' ';
            for (; i < diff.Length && diff[i].Length != 0 && !diff[i].StartsWith("@@ ", StringComparison.Ordinal); i++)
            {
                var s = diff[i];
                if (s == @"\ No newline at end of file")
                {
                    if (prev != '+') oldEnd = false;
                    if (prev != '-') newEnd = false;
                    continue;
                }
                prev = s[0];
                if (prev is not ('+' or '-' or ' ')) throw Conflict();
                if (prev != '+') before.Add(s[1..]);
                if (prev != '-') after.Add(s[1..]);
            }
            if (after.Count == 0 || before.Count != N(2) || after.Count != N(4) || at < boundary
                || at > lines.Count - after.Count || !lines.GetRange(at, after.Count).SequenceEqual(after)) throw Conflict();
            if (at + after.Count == lines.Count)
            {
                if (ends != newEnd) throw Conflict();
                ends = oldEnd;
            }
            lines.RemoveRange(at, after.Count);
            lines.InsertRange(at, before);
            boundary = at + before.Count;
            offset += before.Count - after.Count;
        }
        if (diff.Skip(i).Any(line => line != "")) throw Conflict();
        return string.Join(newline, lines) + (ends && lines.Count > 0 ? newline : "");
    }

    public static string Restore(string directory, string file, string patch, string backups)
    {
        var target = Resolve(directory, file);
        var bytes = File.ReadAllBytes(target);
        var encoding = new UTF8Encoding(false, true);
        var original = Reverse(encoding.GetString(bytes).TrimStart('\uFEFF'), patch);
        var replacement = encoding.GetBytes((bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? "\uFEFF" : "") + original);
        Directory.CreateDirectory(backups);
        var backup = Path.Combine(backups, Guid.NewGuid().ToString("N") + ".bak");
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllBytes(backup, bytes);
        File.WriteAllBytes(temp, replacement);
        try
        {
            if (!File.ReadAllBytes(Resolve(directory, file)).SequenceEqual(bytes)) throw new IOException("El archivo cambió durante la revisión.");
            File.Replace(temp, target, null);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        return backup;
    }
}
