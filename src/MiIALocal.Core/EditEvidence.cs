using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace MiIALocal.Core;

// Read-only evidence for one turn. No file contents or hashes are sent to the agent.
public sealed class EditEvidence
{
    public sealed record Change(string File, string? Patch);
    public sealed record Result(string[] Changed, string[] Unchanged, string[] Unknown);
    private const int Limit = 24;
    private readonly Dictionary<string, string?> before = new(StringComparer.OrdinalIgnoreCase);
    private readonly string root;
    private static string Key(string file) => file.Replace('\\', '/');

    private EditEvidence(string directory) => root = Path.GetFullPath(directory);

    public static EditEvidence Capture(string directory, IEnumerable<string> files)
    {
        var evidence = new EditEvidence(directory);
        foreach (var file in files.Select(Key).Distinct(StringComparer.OrdinalIgnoreCase).Take(Limit))
            evidence.before[file] = evidence.Read(file, false, out _);
        return evidence;
    }

    private string? Read(string file, bool needText, out string? text)
    {
        text = null;
        try
        {
            if (file.Length is 0 or > 512 || (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
                return null;
            var path = ReviewEdit.Resolve(root, file);
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > 4_000_000) return null;
            if (!needText) return Convert.ToHexString(SHA256.HashData(stream));
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            if (stream.Length != bytes.Length) return null;
            text = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
            return Convert.ToHexString(SHA256.HashData(bytes));
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return "absent"; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentException or NotSupportedException) { return null; }
    }

    public Result Check(IEnumerable<Change> changes)
    {
        var edits = changes.ToLookup(c => Key(c.File), StringComparer.OrdinalIgnoreCase);
        List<string> changed = [], unchanged = [], unknown = [];
        foreach (var file in before.Keys.Union(edits.Select(g => g.Key), StringComparer.OrdinalIgnoreCase))
        {
            if (changed.Count + unchanged.Count + unknown.Count >= Limit)
            {
                unknown.Add(file);
                continue;
            }
            var patches = edits[file];
            var complete = edits.Contains(file) && patches.All(edit => !string.IsNullOrEmpty(edit.Patch));
            var now = Read(file, complete, out var text);
            var tracked = before.TryGetValue(file, out var old);
            if (now == null || tracked && old == null) unknown.Add(file);
            else if (tracked && old == now) unchanged.Add(file);
            else if (!edits.Contains(file)) unknown.Add(file);
            else if (tracked && old == "absent" || complete && text != null && MatchesPatch(text, patches))
                changed.Add(file);
            else unknown.Add(file);
        }
        return new(changed.ToArray(), unchanged.ToArray(), unknown.ToArray());
    }

    // Files discovered by the agent have no initial digest. Check the recorded hunks
    // backwards in memory only, including multiple edits that cancel each other out.
    private static bool MatchesPatch(string current, IEnumerable<Change> edits)
    {
        try
        {
            var original = current;
            foreach (var edit in edits.Reverse())
            {
                if (string.IsNullOrEmpty(edit.Patch)) return false;
                original = ReviewEdit.Reverse(original, edit.Patch);
            }
            return current != original;
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException or FormatException
            or ArgumentException or RegexMatchTimeoutException) { return false; }
    }
}
