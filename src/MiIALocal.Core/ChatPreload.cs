using System.Net.Http.Headers;
using System.Text.Json;

namespace MiIALocal.Core;

public sealed partial class RuntimeSupervisor
{
    private const int PreloadDelayMs = 120;
    private const int PreloadReserveTokens = 16 * 1024;
    private CancellationTokenSource? preload;
    public Task<bool>? CurrentPreload { get; private set; }

    public void CancelPreload()
    {
        using var previous = Interlocked.Exchange(ref preload, null);
        previous?.Cancel();
        CurrentPreload = null;
    }

    public void PrepareChat(string id, int context)
    {
        CancelPreload();
        if (!ProcessesHealthy || History is not { } history || !ReleaseProfile.AgentV2
            || !AgentConfiguration.ValidSessionId(id) || activeModel != QwenPlannerProfile.ModelId) return;
        preload = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        CurrentPreload = PrepareAsync(history, id, context, ModelPort, modelKey, preload.Token);
    }

    private async Task<bool> PrepareAsync(ChatHistory history, string id, int context, int port, string key, CancellationToken ct)
    {
        try
        {
            await Task.Delay(PreloadDelayMs, ct).ConfigureAwait(false);
            if (HardwareDetector.RamSample().Free < 2048) return false;
            bool HasTemplate(string session) => File.Exists(Path.Combine(paths.Root, "chat-prefix", session + ".bin"));
            var own = HasTemplate(id);
            var rows = await history.PreloadRowsAsync(id, ct, own ? 100 : 1).ConfigureAwait(false);
            string? template = null;
            List<Dictionary<string, string>>? messages;
            if (own) messages = Prefix(rows, context);
            else
            {
                // Un chat vacío puede preparar las instrucciones y herramientas del mismo proyecto.
                // La solicitud real siempre aporta sus propias instrucciones y permisos.
                if (rows.GetArrayLength() != 0 || await history.GetAsync(id, ct).ConfigureAwait(false) is not { } session
                    || string.IsNullOrWhiteSpace(session.Directory)) return false;
                var chats = await history.ListAsync(session.Directory, ct).ConfigureAwait(false);
                template = chats.FirstOrDefault(chat => chat.Id != id && HasTemplate(chat.Id))?.Id;
                if (template == null) return false;
                messages = [new() { ["role"] = "user", ["content"] = "." }];
            }
            if (messages == null || ct.IsCancellationRequested) return false;
            using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/v1/chat/completions");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            request.Headers.Add("X-Forja-Preload", "1");
            if (template != null) request.Headers.Add("X-Forja-Template", template);
            request.Headers.Add("x-opencode-session-id", id);
            request.Headers.Add("x-session-id", id);
            request.Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(new
                { model = QwenPlannerProfile.ModelId, messages, max_tokens = 1, stream = false }));
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using var reply = await client.SendAsync(request, ct).ConfigureAwait(false);
            return reply.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return false; }
    }

    internal static List<Dictionary<string,string>>? Prefix(JsonElement rows, int context)
    {
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() is < 3 or >= 100) return null;
        if (rows[0].GetProperty("type").GetString() != "idle" || rows[0].GetProperty("outcome").GetString() != "succeeded") return null;
        // Dejar margen para el siguiente turno y evitar precargar un historial próximo a compactarse.
        if (rows[1].TryGetProperty("tokens", out var usage))
        {
            long used = 0;
            foreach (var field in new[] { "input", "output", "reasoning" })
                if (usage.TryGetProperty(field, out var count)) used += count.GetInt32();
            if (usage.TryGetProperty("cache", out var cache) && cache.TryGetProperty("read", out var cached))
                used += cached.GetInt32();
            if (context - used <= PreloadReserveTokens) return null;
        }
        var result = new List<Dictionary<string,string>>();
        var size = 0;
        foreach (var row in rows.EnumerateArray().Reverse())
        {
            var role = row.GetProperty("type").GetString();
            if (role == "idle") continue;
            if (role != (result.Count % 2 == 0 ? "user" : "assistant")) return null;
            string? text;
            if (role == "user")
            {
                if (row.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array && files.GetArrayLength() > 0) return null;
                text = row.GetProperty("text").GetString();
            }
            else
            {
                if (row.GetProperty("finish").GetString() != "stop") return null;
                var parts = row.GetProperty("content").EnumerateArray().Where(p => p.GetProperty("type").GetString() != "reasoning").ToArray();
                if (parts.Length != 1 || parts[0].GetProperty("type").GetString() != "text") return null;
                text = parts[0].GetProperty("text").GetString();
            }
            if (string.IsNullOrWhiteSpace(text) || (size += text.Length) > 600000) return null;
            result.Add(new() { ["role"] = role, ["content"] = text });
        }
        if (result.Count < 2 || result.Count % 2 != 0) return null;
        // Basalt guarda el punto de control justo antes de responder al último usuario.
        result.RemoveAt(result.Count - 1);
        return result;
    }
}
