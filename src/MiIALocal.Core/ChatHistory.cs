using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace MiIALocal.Core;

public sealed record ProjectChat(string Id, string Directory, string Title, long Updated, bool Pinned = false, bool Archived = false);

/// <summary>OpenCode guarda los mensajes. Forja recuerda el chat elegido y las carpetas ocultas en Recientes.</summary>
public sealed class ChatHistory(AppPaths paths, HttpClient client, int port, string password)
{
    public string Home => $"http://127.0.0.1:{port}/";
    private string Index => Path.Combine(paths.Root, "agent-state", "forja-chats.json");
    private string HiddenFile => Path.Combine(paths.Root, "agent-state", "forja-hidden-projects.json");
    // Sólo se guardan referencias locales. Los mensajes y títulos pertenecen a OpenCode.
    private string FlagsFile => Path.Combine(paths.Root, "agent-state", "forja-chat-flags.json");
    private Dictionary<string, string>? flags;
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

    private async Task<JsonElement> RequestAsync(string route, CancellationToken ct, HttpMethod? method = null, object? body = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        using var request = new HttpRequestMessage(method ?? HttpMethod.Get, Home + route);
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", auth);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request, timeout.Token);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>(timeout.Token);
    }

    private ProjectChat? Parse(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("id", out var key)
            || key.ValueKind != JsonValueKind.String || key.GetString() is not { } id || !AgentConfiguration.ValidSessionId(id)
            || !item.TryGetProperty("directory", out var dir) || dir.ValueKind != JsonValueKind.String || dir.GetString() is not { } directory
            || !Path.IsPathFullyQualified(directory) || item.TryGetProperty("parentID", out var parent) && parent.ValueKind == JsonValueKind.String
            || !item.TryGetProperty("time", out var time) || time.ValueKind != JsonValueKind.Object || time.TryGetProperty("archived", out var archived) && archived.ValueKind == JsonValueKind.Number) return null;
        var title = item.TryGetProperty("title", out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null;
        return new(id, Path.TrimEndingDirectorySeparator(directory), string.IsNullOrWhiteSpace(title) ? "Nuevo chat" : title,
            time.TryGetProperty("updated", out var updated) && updated.ValueKind == JsonValueKind.Number && updated.TryGetInt64(out var timestamp) ? timestamp : 0,
            Flags.GetValueOrDefault(id) == "pin", Flags.GetValueOrDefault(id) == "archive");
    }

    public async Task<ProjectChat?> GetAsync(string id, CancellationToken ct) =>
        AgentConfiguration.ValidSessionId(id) ? Parse(await RequestAsync("session/" + id, ct)) : null;

    private static string ChatRoute(ProjectChat chat)
    {
        if (!AgentConfiguration.ValidSessionId(chat.Id)) throw new InvalidDataException("Chat inválido.");
        return "session/" + chat.Id + "?directory=" + Uri.EscapeDataString(chat.Directory);
    }

    public async Task RenameAsync(ProjectChat chat, string title, CancellationToken ct)
    {
        title = title.Trim();
        if (title.Length is 0 or > 160) throw new ArgumentException("Usá un título de 1 a 160 caracteres.");
        var result = Parse(await RequestAsync(ChatRoute(chat), ct, HttpMethod.Patch, new { title }));
        if (result?.Id != chat.Id || result.Title != title) throw new InvalidDataException("No se pudo cambiar el título.");
    }

    public async Task DeleteAsync(ProjectChat chat, CancellationToken ct)
    {
        var result = await RequestAsync(ChatRoute(chat), ct, HttpMethod.Delete);
        if (result.ValueKind != JsonValueKind.True) throw new InvalidDataException("OpenCode no confirmó la eliminación.");
        if (Flags.ContainsKey(chat.Id)) SetFlag(chat.Id, null);
        var index = ReadIndex();
        if (index.GetValueOrDefault(chat.Directory) != chat.Id) return;
        index.Remove(chat.Directory);
        AppPaths.AtomicWrite(Index, JsonSerializer.Serialize(index));
    }

    public async Task<ProjectChat[]> ListAsync(string directory, CancellationToken ct, bool includeArchived = false)
    {
        var route = string.IsNullOrEmpty(directory) ? "experimental/session?roots=true&limit=200"
            : "session?roots=true&limit=200&directory=" + Uri.EscapeDataString(directory);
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
        var chat = Parse(await RequestAsync("session?directory=" + Uri.EscapeDataString(directory), ct, HttpMethod.Post, new { }));
        if (chat is null || !SameFolder(chat.Directory, directory)) throw new InvalidDataException("OpenCode no pudo abrir la carpeta elegida.");
        return AgentConfiguration.ChatUrl(port, chat.Id);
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
                        return AgentConfiguration.ChatUrl(port, saved.Id);
                }
                catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound) { }
            }
            var latest = (await ListAsync(directory, ct)).FirstOrDefault();
            return latest is null ? await NewAsync(directory, ct) : AgentConfiguration.ChatUrl(port, latest.Id);
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or OperationCanceledException or JsonException or InvalidDataException)
        {
            // Un fallo al recuperar el historial no debe descargar el modelo de la GPU.
            return Home;
        }
    }
}
