using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using MiIALocal.Core;

internal static class GromiTests
{
    internal static Task<string> ForjitaFixture(string jpeg) => Forjita.ReportAsync(jpeg, (messages, _) =>
    {
        var text = messages[0]!["content"]![0]!["text"]!.GetValue<string>();
        const string table = """
            | NAME | DAMAGE |
            | --- | --- |
            | [X] Soto | 1962 |
            | Player | 1636 |
            | Other | 2000 |
            | SQUAD TOTALS | 5598 |
            """;
        Scoreboard.Summary(table, Scoreboard.Classify(text), out var report);
        return Task.FromResult(JsonSerializer.SerializeToUtf8Bytes(new { forja_damage_v1 = report }));
    }, CancellationToken.None);

    private static async Task VisionPipeAsync()
    {
        const string jpeg = "data:image/jpeg;base64,/9j/4AAQSkZJRgABAQEAYABgAAD/2wBDAAMCAgMCAgMDAwMEAwMEBQgFBQQEBQoHBwYIDAoMDAsKCwsNDhIQDQ4RDgsLEBYQERMUFRUVDA8XGBYUGBIUFRT/2wBDAQMEBAUEBQkFBQkUDQsNFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBT/wAARCAAIAAgDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwD8qqKKKAP/2Q==";
        var actual = await ForjitaFixture(jpeg);
        if (JsonSerializer.Deserialize<Scoreboard.DamageReport>(actual) is not { total: 5598, players.Length: 3 }
            || await ForjitaFixture("https://invalid.invalid/image.png") != "null"
            || await Forjita.ReportAsync(jpeg, (_, _) => Task.FromResult("{}"u8.ToArray()), CancellationToken.None) != "null")
            throw new InvalidDataException("El conector debe aceptar solo informes de daño estructurados e imágenes locales.");
        var name = $"Forja50.Test.{Guid.NewGuid():N}";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var ct = timeout.Token;
        var calls = 0;
        await using var bridge = new GromiBridge(name, (messages, _) =>
        {
            calls++;
            return Task.FromResult(Encoding.UTF8.GetBytes(messages[^1]!["content"] is System.Text.Json.Nodes.JsonArray ? "image" : "text"));
        });
        async Task<string> Send(string? url, string role = "user")
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(ct);
            object content = url == null ? "Hola" : new object[] {
                new { type = "text", text = "¿Qué ves?" }, new { type = "image_url", image_url = new { url } } };
            var request = JsonSerializer.SerializeToUtf8Bytes(new { messages = new[] { new { role, content } } });
            await pipe.WriteAsync(BitConverter.GetBytes(request.Length), ct);
            await pipe.WriteAsync(request, ct);
            var header = new byte[4];
            try { await pipe.ReadExactlyAsync(header, ct); }
            catch (IOException) { return ""; }
            var bytes = new byte[BitConverter.ToInt32(header)];
            await pipe.ReadExactlyAsync(bytes, ct);
            await pipe.WriteAsync(new byte[] { 1 }, ct);
            return Encoding.UTF8.GetString(bytes);
        }
        string WithDimensions(ushort width, ushort height)
        {
            var bytes = Convert.FromBase64String(jpeg.Split(',')[1]);
            var frame = bytes.AsSpan().IndexOf(new byte[] { 255, 192 });
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(frame + 5), height);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(frame + 7), width);
            return "data:image/jpeg;base64," + Convert.ToBase64String(bytes);
        }
        if (await Send("https://example.invalid/photo.jpg") != "" || await Send("file:///test") != ""
            || await Send(WithDimensions(2561, 100)) != "" || await Send(WithDimensions(100, 2561)) != ""
            || await Send(WithDimensions(1500, 901)) != "" || await Send(WithDimensions(2354, 560)) != "image"
            || await Send(jpeg[..^4] + "!!!!") != "" || await Send(jpeg[..^4]) != ""
            || await Send("data:image/jpeg;base64,AA==") != "" || await Send(jpeg, "assistant") != ""
            || await Send(jpeg) != "image" || await Send(null) != "text" || calls != 3)
            throw new Exception("Validación de adjuntos de Gromi incorrecta");
    }

    internal static async Task LightAsync(string root)
    {
        var paths = new AppPaths(root);
        var name = $"Forja50.Test.{Guid.NewGuid():N}";
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var ct = timeout.Token;
        using var http = new HttpClient();
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var light = await GromiLight.StartAsync(paths, new(), http, null, ct, name);
        using var proc = System.Diagnostics.Process.GetProcessById(light.ProcessId);
        try { await ChatAsync(light, proc, name, timer, ct); }
        finally { await light.DisposeAsync(); }
        if (!proc.HasExited) throw new Exception("El servidor de Gromi quedó activo");
        Console.WriteLine("Servidor detenido");
    }

    private static async Task ChatAsync(GromiLight light, System.Diagnostics.Process proc, string name,
        System.Diagnostics.Stopwatch timer, CancellationToken ct)
    {
        Console.WriteLine($"Inicio {timer.ElapsedMilliseconds} ms, PID {proc.Id}, prioridad {proc.PriorityClass}");
        var messages = new List<object> { new { role = "system", content = "Sos un asistente de chat de Gromi." } };
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        var cpu = proc.TotalProcessorTime;
        foreach (var prompt in new[] { "Estoy jugando con amigos. Nuestro equipo se llama Luna Azul. ¿Cómo los saludo con humor?",
            "¿Cómo se llama mi equipo? Respondé solo con el nombre.",
            "Me frustré al perder varias partidas. ¿Qué me recomendarías? Dame dos consejos cortos." })
        {
            messages.Add(new { role = "user", content = prompt });
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(ct);
            var body = JsonSerializer.SerializeToUtf8Bytes(new { messages });
            timer.Restart();
            await pipe.WriteAsync(BitConverter.GetBytes(body.Length), ct);
            await pipe.WriteAsync(body, ct);
            var header = new byte[4];
            await pipe.ReadExactlyAsync(header, ct);
            var reply = new byte[BitConverter.ToInt32(header)];
            await pipe.ReadExactlyAsync(reply, ct);
            await pipe.WriteAsync(new byte[] { 1 }, ct);
            using var doc = JsonDocument.Parse(reply);
            var answer = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString();
            if (string.IsNullOrWhiteSpace(answer) || answer.Contains("<think>")) throw new Exception("Respuesta de chat inválida");
            if (prompt.StartsWith("¿Cómo se llama") && !answer.Contains("Luna Azul", StringComparison.OrdinalIgnoreCase))
                throw new Exception("Se perdió el nombre del equipo");
            messages.Add(new { role = "assistant", content = answer });
            proc.Refresh();
            Console.WriteLine($"{timer.ElapsedMilliseconds} ms, pico {proc.PeakWorkingSet64 / 1048576} MiB, {doc.RootElement.GetProperty("usage")}, {answer}");
        }
        Console.WriteLine($"CPU media en la prueba {(proc.TotalProcessorTime - cpu).TotalSeconds / elapsed.Elapsed.TotalSeconds:F2} núcleos lógicos");
    }

    private static void CheckForjitaSettings()
    {
        var temp = Directory.CreateTempSubdirectory("forjita-settings-");
        try
        {
            var paths = new AppPaths(temp.FullName);
            var session = Path.Combine(paths.Root, "session.json");
            var servers = Path.Combine(paths.Root, "servers.json");
            File.WriteAllText(session, """
                {"version":1,"session":{"live":true,"mode":{"kind":"by_code","code":"abc","rendezvous_url":"https://example.invalid/"}}}
                """);
            File.WriteAllText(servers, """
                [
                  {"mode":{"kind":"by_code","code":"abc","rendezvous_url":"https://other.invalid"},"resolved_share":"quic://other"},
                  {"mode":{"kind":"remote","server_url":"quic://direct"}},
                  {"mode":{"kind":"remote","server_url":"http://localhost"}},
                  {"mode":{"kind":"by_code","code":"abc","rendezvous_url":"https://example.invalid"},"resolved_share":"quic://match@host:443"}
                ]
                """);
            var choices = GromiServers.Read(paths.Root);
            if (choices.Length != 3 || choices.Count(s => s.LastSession) != 1 || choices[0].Address != "quic://match@host:443")
                throw new Exception("Se confundieron servidores con el mismo código.");
            File.WriteAllText(session, """{"version":1,"session":{"mode":{"kind":"remote","server_url":"quic://direct"}}}""");
            if (GromiServers.Read(paths.Root) is not [{ Address: "quic://direct", LastSession: true }, _, _])
                throw new Exception("La sesión directa debe aparecer primero y una sola vez.");
            File.WriteAllText(servers, "[");
            if (GromiServers.Read(paths.Root).Single().Address != "quic://direct")
                throw new Exception("Se perdió la dirección directa durante una escritura.");
            var key = new string('a', 64);
            var dry = new ForjitaSettings("quic://fixture", Guid.NewGuid().ToString(), Guid.NewGuid().ToString(),
                new string('b', 64), new("", "", "", ""), [key], [new("Uno", key)], false, true);
            if (ForjitaSettings.Load(paths).Enabled) throw new Exception("La conexión nueva debe estar apagada.");
            dry.Save(paths);
            foreach (var invalid in new[] {
                dry with { Live = true }, dry with { Host = "http://localhost" }, dry with { Callers = [] },
                dry with { Players = [new("Uno", key), new("uno", key)] },
                dry with { Guild = "invalid" }, dry with { Chelebot = "invalid" } })
            {
                try { invalid.Save(paths); throw new Exception("Se guardó una configuración inválida."); }
                catch (InvalidDataException) { }
            }
            var config = ForjitaSettings.Load(paths);
            if (config.Live || !config.Enabled || config.Players.Single().Key != key)
                throw new Exception("La simulación perdió sus vínculos.");
            var live = config with { Live = true, Lechear = new("fixture", "j", "w", "p") };
            live.Save(paths);
            if (!ForjitaSettings.Load(paths).Live) throw new Exception("No se guardó el modo automático.");
            (live with { Live = false, Enabled = false }).Save(paths);
            var off = ForjitaSettings.Load(paths);
            if (off.Enabled || off.Live || off.Players.Single().Alias != "Uno")
                throw new Exception("No se pudo apagar Forjita conservando los vínculos.");
        }
        finally { temp.Delete(true); }
    }

    internal static async Task RunAsync()
    {
        CheckForjitaSettings();
        const string board = """
            | NAME | SCORE | ELIMINATIONS | KILLS | ASSISTS | DAMAGE |
            |---|---|---|---|---|---|
            | Alpha | 800 | 4 | 3 | 1 | 123 |
            | Bravo | 400 | 2 | 2 | 0 | 200 |
            | **SQUAD TOTALS** | 1200 | 6 | 5 | 1 | 323 |
            """;
        const string damage = """
            | NAME | DAMAGE |
            | --- | --- |
            | Alpha | 6000 |
            | [ABC]Uno Dos | 1962 |
            | Bravo | 2000 |
            | Charlie | 1539 |
            | SQUAD TOTALS | 11501 |
            """;
        var below = Scoreboard.Classify("@Forjita quien hizo menos de 2000 de daño ?");
        const string matches = "[ABC]Uno Dos · 1962 de daño\nCharlie · 1539 de daño";
        var milk = Scoreboard.Classify("@Forjita lecheá");
        if (Scoreboard.Summary(damage, milk, out var verified) != matches ||
            verified is not { total: 11501, players.Length: 4 } || verified.players[2].damage != 2000 ||
            Scoreboard.Summary(damage.Replace("11501", "11500"), milk, out var badTotal) != null || badTotal != null ||
            Scoreboard.Summary(damage, below, out var ordinary) != matches || ordinary != null)
            throw new Exception("El informe de daño requiere una tabla verificada");
        if (Scoreboard.Summary(damage, below) != matches ||
            Scoreboard.Summary(damage, Scoreboard.Classify("¿Quiénes hicieron menos de 2.000 de daño?")) != matches ||
            Scoreboard.Summary(damage, Scoreboard.Classify("más de 2000 de daño")) != "Alpha · 6000 de daño" ||
            Scoreboard.Summary(damage, Scoreboard.Classify("menos de 100 de daño")) != "Ningún jugador cumple esa condición." ||
            Scoreboard.Summary(damage.Replace("11501", "11500"), below) != null ||
            Scoreboard.Summary(damage.Replace("6000", "?"), below) != null ||
            Scoreboard.Summary(board, below) != "Alpha · 123 de daño\nBravo · 200 de daño")
            throw new Exception("Filtro de daño por jugador incorrecto");
        const string scores = """
            | NAME | SCORE |
            |---|---|
            | [ABC]Uno Dos | 6115 |
            | [ABC]Bravo | 5855 |
            | [ABC]Charlie | 4395 |
            | SQUAD TOTALS | 16365 |
            """;
        var points = Scoreboard.Classify("@Forjita decime el score de todo los usuarios.");
        if (points != Scoreboard.Request.Points || Scoreboard.Classify("score de los usarios") != points ||
            Scoreboard.Classify("**SCORE**") != points ||
            Scoreboard.Classify("puntaje, bajas y daño") != Scoreboard.Request.Full ||
            Scoreboard.Summary(scores, points) != "[ABC]Uno Dos · 6115 puntos\n[ABC]Bravo · 5855 puntos\n[ABC]Charlie · 4395 puntos\n**Total del equipo** · 16365 puntos" ||
            Scoreboard.Summary(scores.Replace("16365", "16366"), points) != null ||
            Scoreboard.Summary(scores.Replace("[ABC]Bravo", "TOTAL"), points) != null ||
            Scoreboard.Summary(scores + "\n| SQUAD TOTALS | 16365 |", points) != null ||
            Scoreboard.Summary(scores, Scoreboard.Request.Full) != null ||
            Scoreboard.Summary(board, points) != "Alpha · 800 puntos\nBravo · 400 puntos\n**Total del equipo** · 1200 puntos")
            throw new Exception("Puntajes por jugador incorrectos");
        if (Scoreboard.Classify("¿Cuántas bajas y daño por jugador?") != Scoreboard.Request.Full ||
            Scoreboard.Classify("¿Qué ves?") != Scoreboard.Request.None ||
            Scoreboard.Summary(board) is not string summary ||
            !summary.Contains("Alpha · 800 puntos · 3 bajas · 123 de daño") ||
            !summary.Contains("5 bajas · 323 de daño") ||
            Scoreboard.Summary(board.Replace("Bravo", "Alpha")) != null ||
            Scoreboard.Summary(board.Replace("Bravo", "?")) != null ||
            Scoreboard.Summary(board.Replace("323", "324")) != null ||
            Scoreboard.Summary(board.Replace("6 | 5", "6 | 6")) != null ||
            Scoreboard.Summary(board.Replace("1200", "1201")) != null ||
            Scoreboard.Summary(board.Replace("KILLS", "OTRA")) != null ||
            Scoreboard.Summary(board[..board.IndexOf("| **", StringComparison.Ordinal)]) != null)
            throw new Exception("Validación de marcador incorrecta");
        if (!GromiLight.UseGpu(0, 7168, 6144) || GromiLight.UseGpu(1, 16384, 16384)
            || GromiLight.UseGpu(0, 7167, 6144) || GromiLight.UseGpu(0, 7168, 6143))
            throw new Exception("La GPU debe tener margen y estar fuera del juego");
        if (!GromiLight.AsksGameTitle("@Lisan al-Gaib De que juego es esta imagen?") ||
            !GromiLight.AsksGameTitle("¿Cómo se llama este videojuego?") ||
            GromiLight.AsksGameTitle("¿Qué juego es mejor para esta PC?") ||
            GromiLight.AsksGameTitle("¿Quién hizo menos de 2000 de daño?"))
            throw new Exception("Clasificación incorrecta de pregunta visual");
        var evidence = new System.Text.Json.Nodes.JsonObject
        {
            ["scene"] = "gameplay", ["view"] = "first_person", ["landscape"] = "island",
            ["hands"] = "gloves_holding_straps", ["minimap"] = "top_left", ["style"] = "realistic"
        };
        if (!GromiLight.GameAnswer(evidence).Contains("Parece Call of Duty: Warzone"))
            throw new Exception("Falta la identificación tentativa");
        evidence["minimap"] = "unknown";
        if (GromiLight.GameAnswer(evidence).Contains("Warzone"))
            throw new Exception("Se asignó un juego sin evidencia suficiente");
        evidence["visible_title"] = "Otro juego";
        if (!GromiLight.GameAnswer(evidence).Contains("Otro juego"))
            throw new Exception("Se ignoró el título visible");
        await VisionPipeAsync();
        if (!GromiLight.VisionFits(true, 3328, 4608) || GromiLight.VisionFits(true, 3327, 6000) ||
            GromiLight.VisionFits(true, 5000, 4607) || !GromiLight.VisionFits(false, 4608, 5120) ||
            GromiLight.VisionFits(false, 4607, 8000) || GromiLight.VisionFits(false, 7000, 5119))
            throw new Exception("Reserva de memoria incorrecta para la visión de Gromi");
        if (GromiGame.CpuLimit(0) != 0 || GromiGame.CpuLimit(1) != 180 || GromiGame.CpuLimit(5555) != 180)
            throw new Exception("La cuota fija del 1,8 % debe aplicarse solo al detectar un juego.");
        if (GromiLight.MemoryProblem(6144, 3072) != null ||
            GromiLight.MemoryProblem(6143, 4096) == null || GromiLight.MemoryProblem(8192, 3071) == null)
            throw new Exception("No se respetaron las reservas de memoria del juego");
        var turns = new System.Text.Json.Nodes.JsonArray();
        foreach (var text in new[] { new string('a', 8000), "último turno" })
            turns.Add(new System.Text.Json.Nodes.JsonObject { ["role"] = "user", ["content"] = text });
        GromiLight.PrepareMessages(turns);
        if (turns.Count != 2 || turns[0]!["role"]!.ToString() != "system" || turns[1]!["content"]!.ToString() != "último turno")
            throw new Exception("Se perdió el turno reciente de Gromi");
        turns[0]!["content"] = "equipo azul";
        turns[1]!["content"] = string.Concat(Enumerable.Repeat("🎮", 5000)) + " fin";
        GromiLight.PrepareMessages(turns);
        if (!turns[0]!["content"]!.ToString().Contains("equipo azul") ||
            !turns[1]!["content"]!.ToString().EndsWith(" fin") || turns[1]!["content"]!.ToString().Contains('\uFFFD'))
            throw new Exception("La ventana de Gromi perdió instrucciones o cortó un carácter");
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
