using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MiIALocal.Core;

// El conversor nativo de OpenCode trabaja en una copia. El servidor principal
// recibe sólo transcripciones, nunca las credenciales ni los permisos de V1.
internal static class ChatMigration
{
    internal static bool Needed(AppPaths paths) =>
        File.Exists(Path.Combine(paths.Root, "agent-data", "opencode", "opencode.db"))
        && !File.Exists(Marker(paths));

    private static string Marker(AppPaths paths) => Path.Combine(paths.Root, "agent-data", "v2", "opencode", "forja-v1.done");

    internal static async Task RunAsync(AppPaths paths, HttpClient client, ChatHistory destination, CancellationToken ct)
    {
        if (!Needed(paths)) return;
        var stage = Directory.CreateTempSubdirectory("Forja-Historial-");
        try
        {
            var copy = Path.Combine(stage.FullName, "data", "opencode", "opencode.db");
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            var source = Path.Combine(paths.Root, "agent-data", "opencode", "opencode.db");
            await SqliteAsync(paths, copy, source, ct);
            var password = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            var port = RuntimeSupervisor.FreePort();
            var env = new Dictionary<string, string>
            {
                ["OPENCODE_PASSWORD"] = password, ["OPENCODE_DISABLE_AUTOUPDATE"] = "true",
                ["OPENCODE_DISABLE_DEFAULT_PLUGINS"] = "true", ["DO_NOT_TRACK"] = "1",
                ["OPENCODE_CONFIG_CONTENT"] = """{"update":"disable","share":"disabled","permissions":[{"action":"*","resource":"*","effect":"deny"}]}"""
            };
            foreach (var key in new[] { "data", "config", "cache", "state" })
                env["XDG_" + key.ToUpperInvariant() + "_HOME"] = Path.Combine(stage.FullName, key);
            await using var converter = OwnedProcess.Start(paths.AgentExe,
                ["serve", "--hostname", "127.0.0.1", "--port", port.ToString()], stage.FullName,
                Path.Combine(stage.FullName, "conversion"), env);
            var auth = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("opencode:" + password));
            await converter.WaitForReadyAsync(client, new($"http://127.0.0.1:{port}/api/info"), auth, TimeSpan.FromMinutes(2), ct);
            var ids = JsonSerializer.Deserialize<string[]>(await SqliteAsync(paths, copy, null, ct))!;
            var reader = new ChatHistory(paths, client, port, password, true);
            foreach (var id in ids)
            {
                ct.ThrowIfCancellationRequested();
                if (!AgentConfiguration.ValidSessionId(id)) throw new InvalidDataException("ID de chat inválido.");
                var export = await reader.ExportAsync(id, ct);
                await destination.ImportAsync(id, export, ct);
            }
            MergeState(paths);
            destination.ReloadFlags();
            AppPaths.AtomicWrite(Marker(paths), ids.Length.ToString());
        }
        finally
        {
            try { stage.Delete(true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    internal static void MergeState(AppPaths paths)
    {
        var state = Path.Combine(paths.Root, "agent-state");
        foreach (var file in new[] { "forja-chats.json", "forja-chat-flags.json", "forja-hidden-projects.json" })
        {
            var source = Path.Combine(state, file);
            if (!File.Exists(source)) continue;
            var target = Path.Combine(state, "v2", file);
            T Read<T>(string path) where T : new() => File.Exists(path)
                ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? new T() : new T();
            if (file == "forja-hidden-projects.json")
            {
                var hidden = Read<List<string>>(target).Union(Read<List<string>>(source), StringComparer.OrdinalIgnoreCase);
                AppPaths.AtomicWrite(target, JsonSerializer.Serialize(hidden));
                continue;
            }
            var map = new Dictionary<string, string>(file == "forja-chats.json" ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            foreach (var path in new[] { target, source })
                foreach (var pair in Read<Dictionary<string, string>>(path)) map.TryAdd(pair.Key, pair.Value);
            AppPaths.AtomicWrite(target, JsonSerializer.Serialize(map));
        }
    }

    // Node pertenece al runtime verificado de Forja. SQLite incluye en la copia
    // las transacciones confirmadas que todavía están en el WAL.
    private static async Task<string> SqliteAsync(AppPaths paths, string copy, string? source, CancellationToken ct)
    {
        const string script = """
            import {DatabaseSync, backup} from 'node:sqlite';
            import {setTimeout as delay} from 'node:timers/promises';
            const [,copy,source] = process.argv;
            const db = new DatabaseSync(source || copy, {readOnly:true});
            try {
              if (source) await backup(db, copy);
              else {
                const status = db.prepare("SELECT value FROM kv WHERE key='migration.v1-v2'");
                const legacy = db.prepare("SELECT 1 FROM sqlite_master WHERE type='table' AND name='session'").get();
                if (legacy) {
                  const end = Date.now() + 300000;
                  while (JSON.parse(status.get()?.value || '{}').phase !== 'completed') {
                    if (Date.now() > end) throw Error('timeout');
                    await delay(250);
                  }
                  if (db.prepare('SELECT id FROM session EXCEPT SELECT id FROM session_v2').get()) throw Error('incomplete');
                }
                const rows = db.prepare('SELECT id FROM session_v2 ORDER BY parent_id IS NOT NULL, time_created, id').all();
                console.log(JSON.stringify(rows.map(row => row.id)));
              }
            } finally {db.close()}
            """;
        var start = new ProcessStartInfo(paths.NodeExe)
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(copy)!, ArgumentList = { "--input-type=module", "-e", script, copy }
        };
        start.Environment.Remove("NODE_OPTIONS");
        if (source != null) start.ArgumentList.Add(source);
        using var process = Process.Start(start) ?? throw new IOException("No se pudo iniciar la copia del historial.");
        var output = process.StandardOutput.ReadToEndAsync(ct);
        var errors = process.StandardError.ReadToEndAsync(ct);
        try { await process.WaitForExitAsync(ct); }
        finally { if (!process.HasExited) process.Kill(true); }
        await errors;
        if (process.ExitCode != 0) throw new InvalidDataException("No se pudo convertir el historial. Los chats originales siguen en OpenCode 1. Reiniciá la IA para reintentar.");
        return await output;
    }
}
