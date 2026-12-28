using System.IO.Pipes;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MiIALocal.Core;

internal sealed class GromiBridge : IAsyncDisposable
{
    private readonly CancellationTokenSource stop = new();
    private readonly Task worker;
    private readonly NamedPipeServerStream pipe;
    private readonly HttpClient? http;
    private readonly bool localChat;

    internal const string PipeName = "Forja50.Gromi.v1";
    private static NamedPipeServerStream CreatePipe(string name) =>
        new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    internal GromiBridge(string name, Func<JsonArray, CancellationToken, Task<byte[]>> chat)
    {
        pipe = CreatePipe(name);
        localChat = true;
        worker = Task.Run(() => ServeAsync(chat, stop.Token));
    }

    internal GromiBridge(int port, string key, string model, string name = PipeName, HttpMessageHandler? handler = null)
    {
        pipe = CreatePipe(name);
        http = new(handler ?? new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{port}/v1/"),
            Timeout = TimeSpan.FromSeconds(180),
            MaxResponseContentBufferSize = 1024 * 1024
        };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        worker = Task.Run(() => ServeAsync(async (messages, ct) =>
        {
            using var response = await http.PostAsJsonAsync("chat/completions",
                new { model, messages, max_tokens = 4096, stream = false }, ct);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsByteArrayAsync(ct);
        }, stop.Token));
    }

    private async Task ServeAsync(Func<JsonArray, CancellationToken, Task<byte[]>> chat, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var connected = false;
            try
            {
                await pipe.WaitForConnectionAsync(ct);
                connected = true;
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(TimeSpan.FromSeconds(10));
                var header = new byte[4];
                await pipe.ReadExactlyAsync(header, deadline.Token);
                var size = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(header);
                if (size is <= 0 or > 1048576) continue;
                var body = new byte[size];
                await pipe.ReadExactlyAsync(body, deadline.Token);
                if (JsonNode.Parse(body) is not JsonObject request || request["messages"] is not JsonArray messages) continue;
                if (messages.Count == 0 || messages.Any(m => m is not JsonObject item || item.Count != 2
                    || item["role"]?.ToString() is not ("system" or "user" or "assistant")
                    || (item["content"]?.GetValueKind() != JsonValueKind.String &&
                        !(localChat && ReferenceEquals(item, messages[^1]) && item["role"]!.ToString() == "user"
                          && item["content"] is JsonArray picture && GromiLight.ValidPicture(picture))))) continue;
                deadline.CancelAfter(TimeSpan.FromSeconds(185));
                // Only the model receives chat messages. OpenCode and its project tools are outside this interface.
                var reply = await chat(messages, deadline.Token);
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(header, reply.Length);
                await pipe.WriteAsync(header, deadline.Token);
                await pipe.WriteAsync(reply, deadline.Token);
                // Disconnect discards unread bytes on Windows. Wait for the reader to acknowledge the frame.
                deadline.CancelAfter(TimeSpan.FromSeconds(5));
                await pipe.ReadExactlyAsync(header.AsMemory(0, 1), deadline.Token);
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or JsonException or ArgumentException or HttpRequestException) { }
            finally { if (connected) pipe.Disconnect(); }
        }
    }

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        try { await worker; }
        finally { pipe.Dispose(); http?.Dispose(); stop.Dispose(); }
    }
}
