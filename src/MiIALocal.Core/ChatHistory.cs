using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace MiIALocal.Core;

public sealed record ProjectChat(string Id, string Directory, string Title, long Updated);

/// <summary>OpenCode guarda los mensajes. Forja sólo recuerda la sesión elegida en cada carpeta.</summary>
public sealed class ChatHistory(AppPaths paths, HttpClient client, int port, string password)
{
    public string Home => $"http://127.0.0.1:{port}/";
    private string Index => Path.Combine(paths.Root, "agent-state", "forja-chats.json");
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

    public void Remember(ProjectChat chat)
    {
        var index = ReadIndex();
        index[chat.Directory] = chat.Id;
        AppPaths.AtomicWrite(Index, JsonSerializer.Serialize(index));
    }

    private async Task<JsonElement> RequestAsync(string route, CancellationToken ct, bool create = false)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        using var request = new HttpRequestMessage(create ? HttpMethod.Post : HttpMethod.Get, Home + route);
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", auth);
        if (create) request.Content = JsonContent.Create(new { });
        using var response = await client.SendAsync(request, timeout.Token);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>(timeout.Token);
    }

    private static ProjectChat? Parse(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("id", out var key)
            || key.ValueKind != JsonValueKind.String || key.GetString() is not { } id || !AgentConfiguration.ValidSessionId(id)
            || !item.TryGetProperty("directory", out var dir) || dir.ValueKind != JsonValueKind.String || dir.GetString() is not { } directory
            || !Path.IsPathFullyQualified(directory) || item.TryGetProperty("parentID", out var parent) && parent.ValueKind == JsonValueKind.String
            || !item.TryGetProperty("time", out var time) || time.ValueKind != JsonValueKind.Object || time.TryGetProperty("archived", out var archived) && archived.ValueKind == JsonValueKind.Number) return null;
        var title = item.TryGetProperty("title", out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null;
        return new(id, Path.TrimEndingDirectorySeparator(directory), string.IsNullOrWhiteSpace(title) ? "Nuevo chat" : title,
            time.TryGetProperty("updated", out var updated) && updated.ValueKind == JsonValueKind.Number && updated.TryGetInt64(out var timestamp) ? timestamp : 0);
    }

    public async Task<ProjectChat?> GetAsync(string id, CancellationToken ct) =>
        AgentConfiguration.ValidSessionId(id) ? Parse(await RequestAsync("session/" + id, ct)) : null;

    public async Task<ProjectChat[]> ListAsync(string directory, CancellationToken ct)
    {
        var route = string.IsNullOrEmpty(directory) ? "experimental/session?roots=true&limit=200"
            : "session?roots=true&limit=200&directory=" + Uri.EscapeDataString(directory);
        var result = await RequestAsync(route, ct);
        if (result.ValueKind != JsonValueKind.Array) throw new JsonException("Respuesta de historial inválida.");
        return result.EnumerateArray().Select(Parse).OfType<ProjectChat>()
            .Where(x => directory.Length == 0 || SameFolder(x.Directory, directory))
            .OrderByDescending(x => x.Updated).ToArray();
    }

    private static bool SameFolder(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);

    public async Task<string> NewAsync(string directory, CancellationToken ct)
    {
        if (!Directory.Exists(directory)) throw new DirectoryNotFoundException("Elegí una carpeta de proyecto válida.");
        var chat = Parse(await RequestAsync("session?directory=" + Uri.EscapeDataString(directory), ct, true));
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
                    if (await GetAsync(last, ct) is { } saved && SameFolder(saved.Directory, directory))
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
