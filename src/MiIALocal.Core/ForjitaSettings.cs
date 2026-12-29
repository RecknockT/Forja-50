using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace MiIALocal.Core;

public sealed record WarzoneLink(string Alias, string Key);
public sealed record LechearFields(string Command, string Game, string Cod, string Members);
public sealed record ForjitaEntry(string Kind, string Guild, string Key, string Name)
{
    public override string ToString() => $"{Name} · {Key[..Math.Min(6,Key.Length)]}…{Key[^4..]}";
}

public sealed record ForjitaSettings(string Host, string Guild, string Channel, string Chelebot,
    LechearFields Lechear, string[] Callers, WarzoneLink[] Players, bool Live = false, bool Enabled = true)
{
    public static ForjitaSettings Empty => new("", "", "", "", new("", "", "", ""), [], [], false, false);
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
    public static string Home(AppPaths paths) => Path.Combine(paths.Root, "Forjita");
    private static string FileName(AppPaths paths) => Path.Combine(Home(paths), "forjita.json");
    public static string Exe => Path.Combine(AppContext.BaseDirectory, "forjita.exe");
    public static bool HasIdentity(AppPaths paths) => File.Exists(Path.Combine(Home(paths), "forjita.dpapi"));
    public string Mode => !Enabled ? "Apagado" : Live ? "Automático" : "Simulación";

    public static ForjitaSettings Load(AppPaths paths)
    {
        if (!File.Exists(FileName(paths))) return Empty;
        var config = JsonSerializer.Deserialize<ForjitaSettings>(File.ReadAllBytes(FileName(paths)), Json);
        if (config is not { Host: not null, Guild: not null, Channel: not null, Chelebot: not null,
            Lechear: { Command: not null, Game: not null, Cod: not null, Members: not null }, Callers: not null, Players: not null }
            || config.Players.Any(p => p is not { Alias: not null, Key: not null }) || config.Callers.Any(k => k == null))
            throw new InvalidDataException("El archivo de Forjita está incompleto.");
        return config;
    }

    public static bool ValidKey(string key) => key.Length == 64 && key.All(c => char.IsAsciiHexDigit(c) && !char.IsUpper(c));
    public static bool ValidHost(string host) => host.StartsWith("quic://", StringComparison.OrdinalIgnoreCase)
        && host.Length <= 4096 && !host.Any(char.IsControl) && host[7..].Split('@')[0] is { Length: > 0 } key
        && key.All(char.IsAsciiLetterOrDigit);

    public void Validate()
    {
        if (Live && !Enabled) throw new InvalidDataException("El modo automático requiere la conexión activa.");
        if (!Enabled) return;
        if (!ValidHost(Host)) throw new InvalidDataException("Pegá la dirección quic:// del servidor.");
        if (!Guid.TryParseExact(Guild,"D",out var guild) || guild == Guid.Empty ||
            !Guid.TryParseExact(Channel,"D",out var channel) || channel == Guid.Empty)
            throw new InvalidDataException("Revisá los identificadores de la comunidad y el canal.");
        if (!ValidKey(Chelebot)) throw new InvalidDataException("Revisá la clave pública de CheleBot.");
        if (Callers.Length == 0 || Callers.Any(k => !ValidKey(k) || k == Chelebot))
            throw new InvalidDataException("Autorizá al menos a un miembro con su clave pública.");
        if (Players.Length == 0 || Players.Any(p => !ValidKey(p.Key) || p.Key == Chelebot ||
            string.IsNullOrWhiteSpace(p.Alias) || p.Alias.Length > 80 || p.Alias.Any(char.IsControl) ||
            p.Alias.IndexOfAny(['?', '�', '@', '|', '\u0060']) >= 0))
            throw new InvalidDataException("Vinculá jugadores con un alias válido y una clave pública de miembro.");
        if (Players.Select(p => p.Alias.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Players.Length)
            throw new InvalidDataException("Hay alias de Warzone repetidos.");
        if (Live && (new[] { Lechear.Command, Lechear.Game, Lechear.Cod, Lechear.Members }
            .Any(v => string.IsNullOrWhiteSpace(v) || v.Any(char.IsControl)) || Lechear.Game == Lechear.Members))
            throw new InvalidDataException("Revisá los cuatro identificadores de Lechear antes de activar el envío.");
    }

    public void Save(AppPaths paths)
    {
        Validate();
        Directory.CreateDirectory(Home(paths));
        var file = FileName(paths);
        var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(this, Json));
            File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
    }

    public static async Task<string> IdentityAsync(AppPaths paths, CancellationToken ct)
    {
        var key = await QueryAsync(paths, null, ct);
        return ValidKey(key) ? key : throw new InvalidDataException("No se pudo verificar la identidad de Forjita.");
    }

    public static async Task<ForjitaEntry[]> DirectoryAsync(AppPaths paths, string host, CancellationToken ct)
    {
        if (!ValidHost(host)) throw new InvalidDataException("Pegá la dirección quic:// del servidor.");
        var rows = JsonSerializer.Deserialize<string[][]>(await QueryAsync(paths, host, ct)) ?? [];
        return rows.Where(r => r.Length == 4 && r[2].Length >= 4).Select(r => new ForjitaEntry(r[0],r[1],r[2],r[3])).ToArray();
    }

    private static async Task<string> QueryAsync(AppPaths paths, string? host, CancellationToken ct)
    {
        if (!File.Exists(Exe)) throw new InvalidDataException("Esta compilación no incluye el conector de Forjita.");
        Directory.CreateDirectory(Home(paths));
        var utf8 = new UTF8Encoding(false);
        using var process = Process.Start(new ProcessStartInfo(Exe, host == null ? "--init" : "--directory")
        {
            WorkingDirectory = Home(paths), UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true,
            StandardInputEncoding = utf8, StandardOutputEncoding = utf8
        }) ?? throw new IOException();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(35));
        try
        {
            if (host != null) await process.StandardInput.WriteLineAsync(host.AsMemory(), limit.Token);
            process.StandardInput.Close();
            var result = await process.StandardOutput.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token);
            if (process.ExitCode != 0) throw new InvalidDataException("No se pudo consultar Forjita. Revisá la identidad y el servidor.");
            return result.Trim();
        }
        finally { if (!process.HasExited) process.Kill(); }
    }
}
