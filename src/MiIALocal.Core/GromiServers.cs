using System.Text.Json;

namespace MiIALocal.Core;

public sealed record GromiServer(string Address, string Label, bool LastSession)
{
    public override string ToString() => LastSession ? Label + " · Última sesión" : Label;
}

public static class GromiServers
{
    private sealed record Mode(string? Kind, string? ServerUrl, string? Code, string? RendezvousUrl);
    private sealed record Session(Mode? Mode);
    private sealed record Saved(int Version, Session? Session);
    private sealed record Entry(Mode? Mode, string? Name, string? ResolvedShare);
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public static GromiServer[] Read()
    {
        var folder = Environment.GetEnvironmentVariable("GROMI_CONFIG_DIR");
        if (string.IsNullOrWhiteSpace(folder))
            folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "gromi");
        return Read(folder);
    }

    private static T? Load<T>(string folder, string name) where T : class
    {
        try
        {
            using var file = new FileStream(Path.Combine(folder, name), FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            if (file.Length > 4 * 1024 * 1024) return null;
            return JsonSerializer.Deserialize<T>(file, Options);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return null;
        }
    }

    internal static GromiServer[] Read(string folder)
    {
        // Gromi's live flag can survive a crash. Use the saved session for ordering only.
        var last = Load<Saved>(folder, "session.json") is { Version: 1 } saved ? saved.Session?.Mode : null;
        var entries = Load<Entry?[]>(folder, "servers.json") ?? [];
        var servers = new Dictionary<string, GromiServer>(StringComparer.Ordinal);
        void Add(string? raw, string? name, bool matched)
        {
            var address = raw?.Trim();
            if (address == null || !ForjitaSettings.ValidHost(address)) return;
            if (servers.TryGetValue(address, out var previous))
            {
                if (matched) servers[address] = previous with { LastSession = true };
                return;
            }
            var id = address[7..].Split('@')[0];
            var title = string.IsNullOrWhiteSpace(name) ? "Servidor" : name.Trim();
            servers[address] = new(address, $"{title} · {id[..Math.Min(10, id.Length)]}", matched);
        }
        foreach (var entry in entries)
        {
            if (entry?.Mode is not { } mode) continue;
            if (mode.Kind == "remote") Add(mode.ServerUrl, entry.Name, false);
            if (mode.Kind == "by_code")
                Add(entry.ResolvedShare, entry.Name, last?.Kind == "by_code"
                    && !string.IsNullOrWhiteSpace(mode.Code) && !string.IsNullOrWhiteSpace(mode.RendezvousUrl)
                    && string.Equals(mode.Code.Trim(), last.Code?.Trim(), StringComparison.OrdinalIgnoreCase)
                    && mode.RendezvousUrl.Trim().TrimEnd('/') == last.RendezvousUrl?.Trim().TrimEnd('/'));
        }
        if (last?.Kind == "remote") Add(last.ServerUrl, null, true);
        return servers.Values.OrderByDescending(s => s.LastSession).ThenBy(s => s.Label).ToArray();
    }
}
