using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace MiIALocal.Core;

public sealed record ProjectChat(string Id, string Directory, string Title, long Updated, bool Pinned = false, bool Archived = false);

/// <summary>OpenCode guarda los mensajes. Forja recuerda el chat elegido y las carpetas ocultas en Recientes.</summary>
public sealed class ChatHistory(AppPaths paths, HttpClient client, int port, string password, bool v2 = false)
{
    public string Home => $"http://127.0.0.1:{port}/";
    private string State => Path.Combine(paths.Root, "agent-state", v2 ? "v2" : "");
    private string Index => Path.Combine(State, "forja-chats.json");
    private string VersionFolder(string session)
    {
        if (!v2 || !AgentConfiguration.ValidSessionId(session)) throw new InvalidDataException("Chat inválido.");
        return Path.Combine(State, "message-versions", session);
    }

    public string SaveVersion(string session, JsonElement messages)
    {
        if (messages.ValueKind != JsonValueKind.Array || messages.GetArrayLength() == 0
            || messages[0].GetProperty("type").GetString() != "user")
            throw new InvalidDataException("La versión debe empezar con tu mensaje.");
        var text = messages.GetRawText();
        var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        AppPaths.AtomicWrite(Path.Combine(VersionFolder(session), key + ".json"), text);
        return key;
    }

    public async Task<JsonElement> ReadVersionAsync(string session, string key, CancellationToken ct)
    {
        if (key.Length != 64 || !key.All(char.IsAsciiHexDigit)) throw new InvalidDataException("Versión inválida.");
        var text = await File.ReadAllTextAsync(Path.Combine(VersionFolder(session), key + ".json"), ct);
        if (Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text))) != key)
            throw new InvalidDataException("La versión guardada cambió.");
        return JsonSerializer.Deserialize<JsonElement>(text);
    }
    private string HiddenFile => Path.Combine(State, "forja-hidden-projects.json");
    // Sólo se guardan referencias locales. Los mensajes y títulos pertenecen a OpenCode.
    private string FlagsFile => Path.Combine(State, "forja-chat-flags.json");
    private Dictionary<string, string>? flags;
    internal void ReloadFlags() => flags = null;
    private Dictionary<string, string> Flags
    {
        get
        {
            if (flags is not null) return flags;
            try
            {
                if (File.Exists(FlagsFile)) flags = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FlagsFile));
            }
            catch (JsonException) { }
            return flags ??= new();
        }
    }

    private void SetFlag(string id, string? flag)
    {
        var next = new Dictionary<string, string>(Flags);
        if (flag is null) next.Remove(id);
        else next[id] = flag;
        AppPaths.AtomicWrite(FlagsFile, JsonSerializer.Serialize(next));
        flags = next;
    }

    public void Pin(ProjectChat chat, bool pinned) => SetFlag(chat.Id, pinned ? "pin" : null);
    public void Archive(ProjectChat chat, bool archived) => SetFlag(chat.Id, archived ? "archive" : null);

    private readonly string auth = Convert.ToBase64String(Encoding.UTF8.GetBytes("opencode:" + password));

    private Dictionary<string, string> ReadIndex()
    {
        try
        {
            if (File.Exists(Index) && JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Index)) is { } map)
                return new(map, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or JsonException or ArgumentException) { }
        return new(StringComparer.OrdinalIgnoreCase);
    }

    private HashSet<string> HiddenProjects()
    {
        try
        {
            if (File.Exists(HiddenFile) && JsonSerializer.Deserialize<string[]>(File.ReadAllText(HiddenFile)) is { } folders)
                return new(folders, StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException) { }
        return new(StringComparer.OrdinalIgnoreCase);
    }

    public void RemoveFromRecents(string directory)
    {
        var hidden = HiddenProjects();
        if (hidden.Add(Path.TrimEndingDirectorySeparator(directory)))
            AppPaths.AtomicWrite(HiddenFile, JsonSerializer.Serialize(hidden));
    }

    public void Remember(ProjectChat chat)
    {
        var index = ReadIndex();
        var directory = Path.TrimEndingDirectorySeparator(chat.Directory);
        var hidden = HiddenProjects();
        if (hidden.Remove(directory)) AppPaths.AtomicWrite(HiddenFile, JsonSerializer.Serialize(hidden));
        index[directory] = chat.Id;
        AppPaths.AtomicWrite(Index, JsonSerializer.Serialize(index));
    }

    internal Task<JsonElement> ExportAsync(string id, CancellationToken ct) =>
        RequestAsync($"experimental/session/{id}/export", ct);

    internal async Task ImportAsync(string id, JsonElement export, CancellationToken ct)
    {
        var info = export.GetProperty("info");
        var location = info.GetProperty("location");
        var messages = export.GetProperty("messages");
        if (info.GetProperty("id").GetString() != id) throw new InvalidDataException("Chat de origen incorrecto.");
        try
        {
            var result = await RequestAsync("experimental/session/import", ct, HttpMethod.Post, new { info, location, messages });
            if (result.GetProperty("id").GetString() != id) throw new InvalidDataException("No se confirmó la importación.");
        }
        catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.Conflict)
        {
            // Una conversación ya importada puede tener respuestas nuevas. Nunca reemplazarla.
            var existing = await ExportAsync(id, ct);
            var current = existing.GetProperty("info");
            if (current.GetProperty("id").GetString() != id || !SameFolder(
                location.GetProperty("directory").GetString()!, current.GetProperty("location").GetProperty("directory").GetString()!))
                throw;
        }
    }

    internal Task<JsonElement> PreloadRowsAsync(string id, CancellationToken ct, int limit = 100) =>
        RequestAsync($"session/{id}/message?order=desc&limit={limit}", ct);

    private async Task<JsonElement> RequestAsync(string route, CancellationToken ct, HttpMethod? method = null, object? body = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(route.StartsWith("experimental/session/", StringComparison.Ordinal) ? 120 : 12));
        using var request = new HttpRequestMessage(method ?? HttpMethod.Get, Home + (v2 ? "api/" : "") + route);
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", auth);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request, timeout.Token);
        response.EnsureSuccessStatusCode();
        if (v2 && response.StatusCode == System.Net.HttpStatusCode.NoContent)
        {
            if (method == HttpMethod.Patch) return await RequestAsync(route, timeout.Token);
            if (method == HttpMethod.Delete) return JsonSerializer.SerializeToElement(true);
        }
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(timeout.Token);
        return v2 ? result.GetProperty("data") : result;
    }

    private ProjectChat? Parse(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object) return null;
        var location = v2 && item.TryGetProperty("location", out var nested) ? nested : item;
        if (location.ValueKind != JsonValueKind.Object || !item.TryGetProperty("id", out var key)
            || key.ValueKind != JsonValueKind.String || key.GetString() is not { } id || !AgentConfiguration.ValidSessionId(id)
            || !location.TryGetProperty("directory", out var dir) || dir.ValueKind != JsonValueKind.String || dir.GetString() is not { } directory
            || !Path.IsPathFullyQualified(directory) || item.TryGetProperty("parentID", out var parent) && parent.ValueKind == JsonValueKind.String
            || !item.TryGetProperty("time", out var time) || time.ValueKind != JsonValueKind.Object || time.TryGetProperty("archived", out var archived) && archived.ValueKind == JsonValueKind.Number) return null;
        var title = item.TryGetProperty("title", out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null;
        return new(id, Path.TrimEndingDirectorySeparator(directory), string.IsNullOrWhiteSpace(title) ? "Nuevo chat" : title,
            time.TryGetProperty("updated", out var updated) && updated.ValueKind == JsonValueKind.Number && updated.TryGetInt64(out var timestamp) ? timestamp : 0,
            Flags.GetValueOrDefault(id) == "pin", Flags.GetValueOrDefault(id) == "archive");
    }

    public async Task<HashSet<string>> ActiveAsync(CancellationToken ct)
    {
        if (!v2) return [];
        var data = await RequestAsync("session/active", ct);
        return data.EnumerateObject().Select(x => x.Name).ToHashSet(StringComparer.Ordinal);
    }

    public async Task<string> ReviewPatchAsync(string session, string message, int index, string file, CancellationToken ct)
    {
        if (!v2 || !AgentConfiguration.ValidSessionId(session) || !message.StartsWith("msg_", StringComparison.Ordinal)
            || message.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch != '_')) throw new InvalidDataException("Mensaje inválido.");
        var row = await RequestAsync($"session/{session}/message/{message}", ct);
        var parts = row.GetProperty("content");
        if (index < 0 || index >= parts.GetArrayLength()) throw new InvalidDataException("Edición inexistente.");
        var part = parts[index];
        var state = part.GetProperty("state");
        if (part.GetProperty("name").GetString() is "edit" or "write" && state.GetProperty("status").GetString() == "completed")
            foreach (var change in state.GetProperty("metadata").GetProperty("files").EnumerateArray())
                if (change.GetProperty("file").GetString() == file && change.GetProperty("status").GetString() == "modified"
                    && !change.TryGetProperty("more", out _) && change.GetProperty("patch").GetString() is { Length: > 0 } patch)
                    return patch;
        throw new InvalidDataException("No se puede deshacer este cambio automáticamente.");
    }

    private readonly long opened = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    private readonly Dictionary<string, VerificationCycle> cycles = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Session, Guid Turn), EditEvidence> snapshots = new();

    public void RememberSnapshot(string session, Guid turn, EditEvidence snapshot)
    {
        if (snapshots.Count >= 32) snapshots.Remove(snapshots.Keys.First());
        snapshots[(session, turn)] = snapshot;
    }

    public EditEvidence? Snapshot(string session, Guid turn) => snapshots.GetValueOrDefault((session, turn));

    public bool VerificationPassed(string session) => cycles.TryGetValue(session, out var cycle) && cycle.Passed;

    public async Task<(bool Sent, string Status)> VerifyTurnAsync(string id, Func<bool> active, CancellationToken ct)
    {
        if (!v2 || !AgentConfiguration.ValidSessionId(id) || !active()) return (false, "");
        if (!cycles.TryGetValue(id, out var cycle))
        {
            var session = await GetAsync(id, ct);
            if (session == null || !active()) return (false, "");
            cycles[id] = cycle = new VerificationCycle(opened, session.Directory);
        }
        var route = $"session/{id}/message?order=desc&limit=";
        var head = await RequestAsync(route + "1", ct);
        if (!active() || !cycle.IsNewIdle(head)) return (false, cycle.Status);
        var page = await RequestAsync(route + "64", ct);
        if (!active()) return (false, "");
        var user = page.EnumerateArray().FirstOrDefault(r => r.TryGetProperty("type", out var t) && t.GetString() == "user");
        var snapshot = user.ValueKind == JsonValueKind.Object &&
            user.TryGetProperty("metadata", out var metadata) && metadata.ValueKind == JsonValueKind.Object &&
            metadata.TryGetProperty("forjaAudit", out var key) && key.ValueKind == JsonValueKind.String &&
            key.TryGetGuid(out var token) ? Snapshot(id, token) : null;
        var next = await Task.Run(() => cycle.Next(page, snapshot), ct);
        if (next == null) return (false, cycle.Status);
        var latest = await RequestAsync(route + "1", ct);
        if (!active() || latest.GetArrayLength() != 1 || latest[0].GetProperty("id").GetString() != cycle.Handled)
            return (false, "");
        var sent = await RequestAsync($"session/{id}/prompt", ct, HttpMethod.Post, new { text = next });
        cycle.PendingUser = sent.GetProperty("id").GetString();
        return (true, cycle.Status);
    }

    public async Task<ProjectChat?> GetAsync(string id, CancellationToken ct) =>
        AgentConfiguration.ValidSessionId(id) ? Parse(await RequestAsync("session/" + id, ct)) : null;

    private string ChatRoute(ProjectChat chat)
    {
        if (!AgentConfiguration.ValidSessionId(chat.Id)) throw new InvalidDataException("Chat inválido.");
        return "session/" + chat.Id + (v2 ? "" : "?directory=" + Uri.EscapeDataString(chat.Directory));
    }

    public async Task RenameAsync(ProjectChat chat, string title, CancellationToken ct)
    {
        title = title.Trim();
        if (title.Length is 0 or > 160) throw new ArgumentException("Usá un título de 1 a 160 caracteres.");
        await VerifyLocationAsync(chat, ct);
        var result = Parse(await RequestAsync(ChatRoute(chat), ct, HttpMethod.Patch, new { title }));
        if (result?.Id != chat.Id || result.Title != title) throw new InvalidDataException("No se pudo cambiar el título.");
    }

    private async Task VerifyLocationAsync(ProjectChat chat, CancellationToken ct)
    {
        if (v2 && (await GetAsync(chat.Id, ct) is not { } current || !SameFolder(current.Directory, chat.Directory)))
            throw new InvalidDataException("El chat ya no pertenece a este proyecto.");
    }

    public async Task DeleteAsync(ProjectChat chat, CancellationToken ct)
    {
        await VerifyLocationAsync(chat, ct);
        var result = await RequestAsync(ChatRoute(chat), ct, HttpMethod.Delete);
        if (result.ValueKind != JsonValueKind.True) throw new InvalidDataException("OpenCode no confirmó la eliminación.");
        if (v2 && Directory.Exists(VersionFolder(chat.Id)))
        {
            foreach (var file in Directory.EnumerateFiles(VersionFolder(chat.Id), "*.json"))
                if (Path.GetFileNameWithoutExtension(file) is { Length: 64 } key && key.All(char.IsAsciiHexDigit))
                    File.Delete(file);
        }
        if (AgentConfiguration.ValidSessionId(chat.Id))
        {
            var template = Path.Combine(paths.Root, "chat-prefix", chat.Id + ".bin");
            try { if (File.Exists(template)) File.Delete(template); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        if (Flags.ContainsKey(chat.Id)) SetFlag(chat.Id, null);
        var index = ReadIndex();
        if (index.GetValueOrDefault(chat.Directory) != chat.Id) return;
        index.Remove(chat.Directory);
        AppPaths.AtomicWrite(Index, JsonSerializer.Serialize(index));
    }

    public async Task<ProjectChat[]> ListAsync(string directory, CancellationToken ct, bool includeArchived = false)
    {
        var route = v2 ? "session?limit=200"
            : string.IsNullOrEmpty(directory) ? "experimental/session?roots=true&limit=200" : "session?roots=true&limit=200";
        if (!string.IsNullOrEmpty(directory)) route += "&directory=" + Uri.EscapeDataString(directory);
        var result = await RequestAsync(route, ct);
        if (result.ValueKind != JsonValueKind.Array) throw new JsonException("Respuesta de historial inválida.");
        var hidden = directory.Length == 0 ? HiddenProjects() : null;
        return result.EnumerateArray().Select(Parse).OfType<ProjectChat>()
            .Where(x => includeArchived || !x.Archived)
            .Where(x => hidden is null ? SameFolder(x.Directory, directory) : !hidden.Contains(x.Directory))
            .OrderByDescending(x => x.Updated).ToArray();
    }

    private static bool SameFolder(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);

    public async Task<string> NewAsync(string directory, CancellationToken ct)
    {
        if (!Directory.Exists(directory)) throw new DirectoryNotFoundException("Elegí una carpeta de proyecto válida.");
        var chat = Parse(v2
            ? await RequestAsync("session", ct, HttpMethod.Post, new { location = new { directory } })
            : await RequestAsync("session?directory=" + Uri.EscapeDataString(directory), ct, HttpMethod.Post, new { }));
        if (chat is null || !SameFolder(chat.Directory, directory)) throw new InvalidDataException("OpenCode no pudo abrir la carpeta elegida.");
        return AgentConfiguration.ChatUrl(port, chat.Id, v2);
    }

    public async Task<string> BrowseAsync(string directory, CancellationToken ct)
    {
        var chats = await ListAsync("", ct);
        var last = ReadIndex().GetValueOrDefault(Path.TrimEndingDirectorySeparator(directory));
        var chat = chats.FirstOrDefault(c => c.Id == last && SameFolder(directory, c.Directory))
            ?? chats.FirstOrDefault(c => SameFolder(directory, c.Directory)) ?? chats.FirstOrDefault();
        return chat == null ? Home : AgentConfiguration.ChatUrl(port, chat.Id, v2);
    }

    public async Task<string> SelectedAsync(string directory, string id, CancellationToken ct)
    {
        if (!AgentConfiguration.ValidSessionId(id) || await GetAsync(id, ct) is not { } chat
            || !SameFolder(directory, chat.Directory))
            throw new InvalidDataException("El chat elegido ya no está disponible en este proyecto.");
        return AgentConfiguration.ChatUrl(port, chat.Id, v2);
    }

    public async Task<string> ResumeAsync(string directory, CancellationToken ct)
    {
        if (!Directory.Exists(directory)) return Home;
        try
        {
            var last = ReadIndex().GetValueOrDefault(Path.TrimEndingDirectorySeparator(directory));
            if (last is not null && AgentConfiguration.ValidSessionId(last))
            {
                try
                {
                    if (await GetAsync(last, ct) is { Archived: false } saved && SameFolder(saved.Directory, directory))
                        return AgentConfiguration.ChatUrl(port, saved.Id, v2);
                }
                catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound) { }
            }
            var latest = (await ListAsync(directory, ct)).FirstOrDefault();
            return latest is null ? await NewAsync(directory, ct) : AgentConfiguration.ChatUrl(port, latest.Id, v2);
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or OperationCanceledException or JsonException or InvalidDataException)
        {
            // Un fallo al recuperar el historial no debe descargar el modelo de la GPU.
            return Home;
        }
    }
}
