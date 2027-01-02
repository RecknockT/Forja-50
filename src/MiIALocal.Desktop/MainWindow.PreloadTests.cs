using System.Diagnostics;
using System.Text.Json;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class MainWindow
{
#if FORJA_DEVELOPMENT
    private bool SmokeVisionRejected()
    {
        if (App.Argument("--smoke-engine") != "basalt12") return false;
        foreach (var file in Directory.EnumerateFiles(paths.Logs, "modelo*.out.log"))
        {
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                while (reader.ReadLine() is { } line)
                    if (line.Contains("error: the image could not be read: insufficient RAM or commit for the image encoder",
                            StringComparison.Ordinal)) return true;
            }
            catch (IOException) { } // El registro puede estar en uso al cerrar el servidor.
        }
        return false;
    }

    private async Task SmokeVisionAsync(string folder)
    {
        if (App.Arguments.Contains("--smoke-history-change"))
        {
            if (App.Argument("--smoke-prefix-chat") == null || !App.Arguments.Contains("--smoke-new-images"))
                throw new InvalidOperationException("El cambio de historial requiere prefijo y capturas alternativas.");
            var passed = true;
            for (int turn = 0; turn < 3; turn++)
            {
                if (turn > 0)
                {
                    await NewSmokeChatAsync();
                    await SmokeReadToolAsync(folder, turn);
                }
                passed &= await SmokeVisionBatchAsync(folder, true, historyTurn: turn);
            }
            if (!passed) throw new InvalidDataException("Falló la comprobación visual del historial.");
            return;
        }
        var exact = await SmokeVisionBatchAsync(folder, false);
        if (App.Arguments.Contains("--smoke-code-images"))
            exact &= await SmokeVisionBatchAsync(folder, true);
        if (App.Arguments.Contains("--smoke-third-images") && App.Arguments.Contains("--smoke-code-images"))
            exact &= await SmokeVisionBatchAsync(folder, true, true);
        if (!exact) throw new InvalidDataException("La respuesta visual no coincidió con el JSON esperado.");
    }

    private async Task<bool> SmokeVisionBatchAsync(string folder, bool code, bool third = false, int? historyTurn = null)
    {
        bool fresh = code && App.Arguments.Contains("--smoke-new-images") &&
            (third || App.Argument("--smoke-prefix-chat") != null);
        string[] files = code
            ? ["vision-codigo/1920x1080.png", "vision-codigo/1080x1920.png", "vision-codigo/3840x2160.png"]
            : ["load-preview/carga.png", "profile-preview/menu.png", "profile-preview/perfil.png"];
        bool replaceVertical = historyTurn == 1 && App.Arguments.Contains("--smoke-history-mixed");
        bool publicBatch = historyTurn.HasValue && App.Argument("--smoke-prefix-chat") == "muse-release";
        var images = files.Select(f =>
        {
            var useNew = fresh && !(replaceVertical && f == files[1]);
            var relative = useNew ? f.Replace("vision-codigo/", "vision-codigo-nuevo/") : f;
            if (publicBatch) relative = "vision-publico/" + (replaceVertical && f == files[1] ? "1080x1920-b.png" : Path.GetFileName(f));
            var bytes = File.ReadAllBytes(Path.Combine(GlimmerArtifacts, relative));
            if (!third || fresh) return Convert.ToBase64String(bytes);
            // Una columna menos cambia la imagen que recibe el codificador sin tocar el texto.
            using var input = new MemoryStream(bytes);
            var frame = System.Windows.Media.Imaging.BitmapFrame.Create(input);
            var crop = new System.Windows.Media.Imaging.CroppedBitmap(frame,
                new System.Windows.Int32Rect(0, 0, frame.PixelWidth - 1, frame.PixelHeight));
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(crop));
            using var output = new MemoryStream();
            encoder.Save(output);
            return Convert.ToBase64String(output.ToArray());
        }).ToArray();
        var prompt = code
            ? "Leé las tres capturas de código en orden. Devolvé únicamente un array JSON de tres arrays. En cada uno escribí los tres enteros asignados a las constantes de esa captura, en orden de arriba abajo. Sin Markdown ni explicaciones."
            : """
            Analizá estas tres capturas de la interfaz en orden. Respondé solo con un array JSON de tres arrays, sin Markdown ni explicación. Respetá mayúsculas y acentos.
            1. [número de paso, total de pasos, modelo de IA, placa sin marca, contexto con sufijo K, porcentaje entero, texto del botón].
            2. [inicial del avatar, opción con engranaje, segunda opción, última opción].
            3. [inicial del avatar, array de extensiones de imagen en orden sin puntos, límite en MB como entero, texto del botón a la derecha, texto del botón a su izquierda].
            No transcribas nombres completos.
            """;
        var expected = fresh ? "[[24576,65536,8192],[896,3,180000],[14250,2048,14750]]"
            : code ? "[[13600,13500,1050],[131072,512,98304],[1050,13600,13500]]" : """
            [[2,3,"Qwen4","RTX 5080","128K",63,"Cancelar"],["Á","Configuración","Preferencias del chat","Ayuda"],["M",["JPG","PNG","BMP"],20,"Guardar cambios","Cancelar"]]
            """;
        if (historyTurn.HasValue)
        {
            prompt = "Devolvé únicamente un array JSON de cuatro elementos. Primero el entero que se asignó a sample0 en el código de mi mensaje anterior. Luego tres arrays, uno por captura en el orden adjunto, con los tres enteros asignados a las constantes de esa captura de arriba abajo. Sin Markdown.";
            if (publicBatch) expected = replaceVertical
                ? "[[2048,16,65536],[896,8192,2048],[3,131072,2048]]"
                : "[[2048,16,65536],[8192,24576,8192],[3,131072,2048]]";
            expected = $"[{(historyTurn == 1 ? 68721 : 42175)}," + expected[1..];
            if (replaceVertical) expected = expected.Replace("[896,3,180000]", "[131072,512,98304]");
        }
        Task<string> Js(string source) => Chat.CoreWebView2.ExecuteScriptAsync(source).WaitAsync(TimeSpan.FromSeconds(10));
        var watch = Stopwatch.StartNew();
        var attach = $$"""
            (() => {
              if (!window.insertVoice({{JsonSerializer.Serialize(prompt)}},false)) return false;
              const transfer = new DataTransfer(), input = document.getElementById("files");
              {{JsonSerializer.Serialize(images)}}.forEach((b,i) => transfer.items.add(new File(
                [Uint8Array.from(atob(b), c=>c.charCodeAt(0))], i+".png", {type:"image/png"})));
              input.files = transfer.files;
              input.dispatchEvent(new Event("change"));
              return true;
            })()
            """;
        while (await Js(attach) != "true")
        {
            if (watch.Elapsed.TotalSeconds > 10) throw new TimeoutException("Chat ocupado antes de adjuntar.");
            await Task.Delay(300);
        }
        while (await Js("document.querySelectorAll('#attachments button').length") != "3")
        {
            if (watch.Elapsed.TotalSeconds > 20) throw new TimeoutException("No se adjuntaron las tres capturas.");
            await Task.Delay(150);
        }
        if (!code && App.Arguments.Contains("--smoke-attachment-delay"))
            await Task.Delay(2000);
        var beforeSendMs = watch.ElapsedMilliseconds;
        await Js("document.getElementById('send').click()");
        var nextCheck = TimeSpan.FromSeconds(2);
        while (await Js($"document.querySelectorAll('article.assistant .responseTime').length >= {(historyTurn.HasValue ? 2 : third ? 4 : code ? 3 : 2)}") != "true")
        {
            if (watch.Elapsed >= nextCheck)
            {
                if (SmokeVisionRejected())
                    throw new InvalidDataException("Basalt rechazó la imagen por falta de RAM o margen de compromiso.");
                nextCheck = watch.Elapsed + TimeSpan.FromSeconds(1);
            }
            if (watch.Elapsed.TotalSeconds > 180) throw new TimeoutException("El agente no terminó la consulta visual.");
            await Task.Delay(200);
        }
        var answer = JsonSerializer.Deserialize<string>(await Js("""
            Array.from([...document.querySelectorAll('article.assistant .responseTime')].at(-1).closest('article')
              .querySelectorAll(':scope > p'), p => p.innerText).join('\n')
            """));
        var exact = false;
        try { exact = System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(expected),
            System.Text.Json.Nodes.JsonNode.Parse(answer ?? "")); }
        catch (JsonException) { }
        AppPaths.AtomicWrite(Path.Combine(folder, historyTurn.HasValue ? $"historial-{historyTurn}.json" : third ? "tercero.json" : code ? "codigo.json" : "vision.json"),
            JsonSerializer.Serialize(new { exact, elapsedMs = watch.ElapsedMilliseconds, beforeSendMs, context = settings.ContextTokens, fresh }));
        return exact;
    }

    private async Task NewSmokeChatAsync()
    {
        var target = await runtime.History!.NewAsync(settings.LastProject, default);
        await OpenChatAsync(target);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (Chat.Source?.AbsoluteUri != target ||
            JsonSerializer.Deserialize<string>(await Chat.CoreWebView2.ExecuteScriptAsync("location.href").WaitAsync(TimeSpan.FromSeconds(5))) != target ||
            await Chat.CoreWebView2.ExecuteScriptAsync("typeof window.insertVoice === 'function'").WaitAsync(TimeSpan.FromSeconds(5)) != "true")
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("No se abrió el historial de ensayo.");
            await Task.Delay(150);
        }
    }

    private async Task SmokeReadToolAsync(string folder, int turn = 0)
    {
        if (App.Argument("--data-root") == null || App.Argument("--smoke-engine") == null ||
            settings.Permissions != PermissionMode.ReadOnly || settings.LastProject != Path.Combine(paths.Root, "workspace"))
            throw new InvalidOperationException("Se requieren un proyecto temporal y permisos de lectura.");
        var workspace = Path.Combine(paths.Root, "workspace");
        if (File.GetAttributes(workspace).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidOperationException("El espacio de prueba debe ser una carpeta local.");
        var paired = App.Arguments.Contains("--smoke-paired-read");
        var token = paired ? "acf618409eda" : Guid.NewGuid().ToString("N")[..12];
        var name = paired ? "prueba-0fa2e6bbadb2402099244f4c8112b69c.txt" : $"prueba-{Guid.NewGuid():N}.txt";
        var projectRead = App.Arguments.Contains("--smoke-project-read");
        var multi = App.Arguments.Contains("--smoke-project-pair");
        var replacement = App.Arguments.Contains("--smoke-project-line");
        if (turn == 0 && !projectRead)
        {
            await using var file = new FileStream(Path.Combine(workspace, name), FileMode.CreateNew, FileAccess.Write);
            await file.WriteAsync(System.Text.Encoding.UTF8.GetBytes(token));
        }
        var question = $"Usá la herramienta de lectura para leer {name} del proyecto. Respondé únicamente con su contenido.";
        if (projectRead && multi)
        {
            token = "internal static uint CpuLimit(int game) => game == 0 ? 0u : 150u;|" +
                "internal static int ThreadBudget(int processors, bool gaming) => Math.Clamp(processors / 2, 1, gaming ? 1 : 8);";
            question = "Leé GromiGame.cs y VoiceTurn.cs usando herramientas. Cambiá solo los límites durante el juego a 150 en CpuLimit y a 1 en ThreadBudget. Devolvé las dos líneas completas modificadas en ese orden, conservando el formato original sin sangría, separadas por | sin espacios alrededor del separador. Una sola línea de respuesta, sin Markdown ni explicación. No escribas archivos.";
        }
        else if (projectRead && replacement)
        {
            token = "internal static uint CpuLimit(int game) => game == 0 ? 0u : 150u;";
            question = "Leé GromiGame.cs con la herramienta de lectura. Cambiá solo el límite de CpuLimit durante el juego a 150. Devolvé únicamente la línea completa modificada manteniendo el estilo exacto, sin Markdown. No escribas archivos.";
        }
        else if (projectRead)
        {
            token = "cod|180";
            question = "Leé GromiGame.cs con la herramienta de lectura. ¿Qué nombre busca GetProcessesByName y qué entero devuelve CpuLimit cuando game es distinto de cero? Respondé solo nombre|entero sin espacios ni comillas.";
        }
        else if (App.Argument("--smoke-prefix-chat") != null)
        {
            var real = App.Arguments.Contains("--smoke-history-real");
            var count = real ? 1 : App.Arguments.Contains("--smoke-history-mixed") ? 3072 : 1024;
            var history = string.Join("\n", Enumerable.Range(0, count).Select(i => $"const sample{i} = {10000 + i};"));
            if (App.Arguments.Contains("--smoke-history-change"))
                history = history.Replace("sample0 = 10000;", turn == 1 ? "sample0 = 68721;" : "sample0 = 42175;");
            if (real) history += "\n" + await File.ReadAllTextAsync(Path.Combine(paths.Root, "historial.txt"));
            question = $"Código de referencia para el historial. No lo modifiques.\n{history}\n\n{question}";
            if (App.Arguments.Contains("--smoke-new-images"))
                question += $" Hacé una única llamada a read con la ruta relativa {name}. No listes el directorio.";
        }
        var watch = Stopwatch.StartNew();
        var action = "window.insertVoice?.(" + JsonSerializer.Serialize(question) + ",true)";
        while (await Chat.CoreWebView2.ExecuteScriptAsync(action).WaitAsync(TimeSpan.FromSeconds(5)) != "true")
        {
            if (watch.Elapsed.TotalSeconds > 10) throw new TimeoutException("No se pudo enviar la consulta de lectura.");
            await Task.Delay(150);
        }
        const string probe = """
            (() => {
              const last = document.querySelector('article.assistant .responseTime')?.closest('article');
              if (!last) return null;
              return {answer: [...last.querySelectorAll(':scope > p')].map(p => p.innerText).join(' ').trim(),
                      tools: document.querySelectorAll('.operation').length,
                      errors: document.querySelectorAll('.operation .failed').length};
            })()
            """;
        while (watch.Elapsed.TotalSeconds < 120)
        {
            await Task.Delay(200);
            var json = await Chat.CoreWebView2.ExecuteScriptAsync(probe).WaitAsync(TimeSpan.FromSeconds(5));
            if (json == "null") continue;
            using var result = JsonDocument.Parse(json);
            var tools = result.RootElement.GetProperty("tools").GetInt32();
            var errors = result.RootElement.GetProperty("errors").GetInt32();
            var answer = result.RootElement.GetProperty("answer").GetString();
            var exact = answer == token;
            AppPaths.AtomicWrite(Path.Combine(folder, turn == 0 ? "lectura.json" : $"lectura-{turn}.json"),
                JsonSerializer.Serialize(new { tools, errors, exact, paired, elapsedMs = watch.ElapsedMilliseconds }));
            if (projectRead && multi)
            {
                if (exact && tools > 0 && errors == 0)
                    AppPaths.AtomicWrite(Path.Combine(folder, $"lineas-{turn}.txt"), answer!);
                if (turn == 0)
                {
                    for (int round = 1; round < 5; round++)
                    {
                        await NewSmokeChatAsync();
                        await SmokeReadToolAsync(folder, round);
                    }
                    if (Enumerable.Range(0, 5).Any(i => !File.Exists(Path.Combine(folder, $"lineas-{i}.txt"))))
                        throw new InvalidDataException("Alguna edición de dos archivos no coincidió.");
                }
                return;
            }
            if (!exact || tools == 0 || errors != 0) throw new InvalidDataException("La lectura desde el chat no pasó la comprobación.");
            return;
        }
        throw new TimeoutException("El agente no terminó la lectura.");
    }
#endif

    private async Task SmokePreloadAsync(string folder, string url, int lines)
    {
        if (App.Argument("--data-root") == null || settings.Permissions != PermissionMode.ReadOnly
            || lines is < 1 or > 8000) throw new InvalidOperationException("Prueba solo en entorno aislado de lectura.");
        var history = runtime.History!;
        var deadline = DateTime.UtcNow.AddMinutes(4);
        async Task<string> Js(string code) => JsonSerializer.Deserialize<string>(
            await Chat.CoreWebView2.ExecuteScriptAsync(code).WaitAsync(TimeSpan.FromSeconds(5))) ?? "";
        void Log(string message) => File.AppendAllText(Path.Combine(folder, "times.txt"), message + Environment.NewLine);
        async Task Open(string target)
        {
            await OpenChatAsync(target);
            while (Chat.Source?.AbsoluteUri != target || await Js("location.href") != target || await Js("typeof window.insertVoice") != "function")
            {
                if (DateTime.UtcNow > deadline) throw new TimeoutException("Navegación");
                await Task.Delay(150);
            }
        }
        async Task Send(string question, int index)
        {
            var action = "window.insertVoice?.(" + JsonSerializer.Serialize(question) + ",true)?'ok':''";
            while (await Js(action) != "ok")
            {
                if (DateTime.UtcNow > deadline) throw new TimeoutException("Envío");
                await Task.Delay(150);
            }
            var watch = Stopwatch.StartNew();
            while (true)
            {
                await Task.Delay(75);
                var timing = await Js($"document.querySelectorAll('.responseTime')[{index}]?.innerText || ''");
                if (timing.Length > 0)
                {
                    Log($"{watch.ElapsedMilliseconds} ms {timing}");
                    await Task.Delay(1400);
                    break;
                }
                if (DateTime.UtcNow > deadline) throw new TimeoutException("Respuesta");
            }
        }
        await Open(url);
        var payload = string.Join("\n", Enumerable.Range(0, lines).Select(i => $"event {i} status {100+i%899} ok"));
        await Send($"Recordá la clave LIMA728. Registro de prueba:\n{payload}\nRespondé solamente OK.", 0);
        await Open(await history.NewAsync(settings.LastProject, default));
        await Send("Respondé solamente hola.", 0);
        var elapsed = Stopwatch.StartNew();
        await Open(url);
        while (runtime.CurrentPreload == null && elapsed.Elapsed.TotalSeconds < 10) await Task.Delay(80);
        var prepared = runtime.CurrentPreload is { } pending && await pending;
        Log($"precarga={prepared} apertura={elapsed.ElapsedMilliseconds} ms");
        await Send("¿Cuál era la clave? Respondé solo la clave.", 1);
        var answer = await Js("Array.from(document.querySelectorAll('.assistant')).at(-1)?.innerText || ''");
        Log(answer[..Math.Min(answer.Length, 300)]);
        var match = System.Text.RegularExpressions.Regex.Match(answer, @"Caché ([0-9.]+) tokens");
        if (!prepared || !answer.Contains("LIMA728") || !match.Success || int.Parse(match.Groups[1].Value.Replace(".", "")) < lines * 9) throw new InvalidDataException("Revisar la precarga o la respuesta.");
        AppPaths.AtomicWrite(Path.Combine(folder,"resultado.json"),JsonSerializer.Serialize(new {status="PASS",settings.ContextTokens}));
    }
}
