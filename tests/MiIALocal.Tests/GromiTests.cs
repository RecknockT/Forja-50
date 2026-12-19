using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using MiIALocal.Core;

internal static class GromiTests
{
    internal static async Task RunAsync()
    {
        var name = $"Forja50.Test.{Guid.NewGuid():N}";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var ct = timeout.Token;
        var handler = new Model();
        await using (var bridge = new GromiBridge(12345, "test-key", "test-model", name, handler))
        {
            using (var bad = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous))
            {
                await bad.ConnectAsync(ct);
                await bad.WriteAsync(BitConverter.GetBytes(int.MaxValue), ct);
            }
            for (var turn = 1; turn <= 2; turn++)
            {
                using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(ct);
                var request = Encoding.UTF8.GetBytes("""{"model":"ignored","tools":[{}],"messages":[{"role":"user","content":"¡Hola!"}]}""");
                await pipe.WriteAsync(BitConverter.GetBytes(request.Length), ct);
                await pipe.WriteAsync(request, ct);
                var header = new byte[4];
                await pipe.ReadExactlyAsync(header, ct);
                var reply = new byte[BitConverter.ToInt32(header)];
                await pipe.ReadExactlyAsync(reply, ct);
                await pipe.WriteAsync(new byte[] { 1 }, ct);
                if (Encoding.UTF8.GetString(reply) != Model.Reply || handler.Calls != turn) throw new Exception("Respuesta inesperada");
            }
        }
        using var closed = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        try { await closed.ConnectAsync(100, ct); throw new Exception("La conexión siguió abierta"); }
        catch (TimeoutException) { }
        Console.WriteLine("Gromi OK");
    }

    private sealed class Model : HttpMessageHandler
    {
        public int Calls;
        public const string Reply = """{"choices":[{"message":{"content":"¡Hola!"}}],"usage":{"total_tokens":7}}""";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            var body = JsonSerializer.Deserialize<JsonElement>(await request.Content!.ReadAsStringAsync(ct));
            if (request.RequestUri?.ToString() != "http://127.0.0.1:12345/v1/chat/completions"
                || request.Headers.Authorization?.ToString() != "Bearer test-key"
                || body.GetProperty("model").GetString() != "test-model"
                || body.GetProperty("messages")[0].GetProperty("content").GetString() != "¡Hola!"
                || body.TryGetProperty("tools", out _)) throw new Exception("Solicitud inesperada");
            return new HttpResponseMessage { Content = new StringContent(Reply) };
        }
    }
}
