using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace MiIALocal.Core;

internal static class AjaxStream
{
    // La devolución contiene el texto acumulado. La interfaz puede descartar cuadros intermedios.
    internal static async Task<string> ReadAsync(HttpClient client, object request, Action<string> publish, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(client.Timeout);
        var token = timeout.Token;
        using var message = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions") { Content = JsonContent.Create(request) };
        using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentType?.MediaType == "application/json")
        {
            await response.Content.LoadIntoBufferAsync(1048576, token).ConfigureAwait(false);
            using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
            return Complete(json.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString());
        }

        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var text = new StringBuilder();
        var elapsed = Stopwatch.StartNew();
        var sent = 0;
        var bytes = 0;
        while (await reader.ReadLineAsync(token).ConfigureAwait(false) is { } line)
        {
            token.ThrowIfCancellationRequested();
            bytes += Encoding.UTF8.GetByteCount(line) + 1;
            if (bytes > 4194304) throw new InvalidDataException("Respuesta demasiado grande.");
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            var data = line[5..].Trim();
            if (data == "[DONE]")
            {
                var result = Complete(text.ToString());
                if (sent != text.Length) publish(result);
                return result;
            }
            if (data.Length == 0) continue;
            using var frame = JsonDocument.Parse(data);
            var root = frame.RootElement;
            if (root.TryGetProperty("error", out _)) throw new InvalidDataException("Ajax interrumpió la respuesta.");
            if (!root.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0 ||
                !choices[0].TryGetProperty("delta", out var delta) || !delta.TryGetProperty("content", out var content) ||
                content.ValueKind != JsonValueKind.String) continue;
            text.Append(content.GetString());
            if (text.Length > sent && (sent == 0 || elapsed.ElapsedMilliseconds >= 50))
            {
                publish(text.ToString());
                sent = text.Length;
                elapsed.Restart();
            }
        }
        throw new EndOfStreamException("La respuesta de Ajax quedó incompleta.");
    }

    private static string Complete(string? value) => string.IsNullOrWhiteSpace(value)
        ? throw new InvalidDataException("Ajax devolvió una respuesta vacía.") : value.Trim();
}
