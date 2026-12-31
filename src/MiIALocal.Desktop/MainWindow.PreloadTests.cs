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
        var exact = await SmokeVisionBatchAsync(folder, false);
        if (App.Arguments.Contains("--smoke-code-images"))
            exact &= await SmokeVisionBatchAsync(folder, true);
        if (!exact) throw new InvalidDataException("La respuesta visual no coincidió con el JSON esperado.");
    }

    private async Task<bool> SmokeVisionBatchAsync(string folder, bool code)
    {
        string[] files = code
            ? ["vision-codigo/1920x1080.png", "vision-codigo/1080x1920.png", "vision-codigo/3840x2160.png"]
            : ["load-preview/carga.png", "profile-preview/menu.png", "profile-preview/perfil.png"];
        var images = files.Select(f => Convert.ToBase64String(File.ReadAllBytes(Path.Combine(GlimmerArtifacts, f)))).ToArray();
        var prompt = code
            ? "Leé las tres capturas de código en orden. Devolvé únicamente un array JSON de tres arrays. En cada uno escribí los tres enteros asignados a las constantes de esa captura, en orden de arriba abajo. Sin Markdown ni explicaciones."
            : """
            Analizá estas tres capturas de la interfaz en orden. Respondé solo con un array JSON de tres arrays, sin Markdown ni explicación. Respetá mayúsculas y acentos.
            1. [número de paso, total de pasos, modelo de IA, placa sin marca, contexto con sufijo K, porcentaje entero, texto del botón].
            2. [inicial del avatar, opción con engranaje, segunda opción, última opción].
            3. [inicial del avatar, array de extensiones de imagen en orden sin puntos, límite en MB como entero, texto del botón a la derecha, texto del botón a su izquierda].
            No transcribas nombres completos.
            """;
        var expected = code ? "[[13600,13500,1050],[131072,512,98304],[1050,13600,13500]]" : """
            [[2,3,"Qwen4","RTX 5080","128K",63,"Cancelar"],["Á","Configuración","Preferencias del chat","Ayuda"],["M",["JPG","PNG","BMP"],20,"Guardar cambios","Cancelar"]]
            """;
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
        while (await Js($"document.querySelectorAll('article.assistant .responseTime').length >= {(code ? 3 : 2)}") != "true")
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
        AppPaths.AtomicWrite(Path.Combine(folder, code ? "codigo.json" : "vision.json"),
            JsonSerializer.Serialize(new { exact, elapsedMs = watch.ElapsedMilliseconds, beforeSendMs, context = settings.ContextTokens }));
        return exact;
    }

    private async Task SmokeReadToolAsync(string folder)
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
        await using (var file = new FileStream(Path.Combine(workspace, name), FileMode.CreateNew, FileAccess.Write))
            await file.WriteAsync(System.Text.Encoding.UTF8.GetBytes(token));
        var question = $"Usá la herramienta de lectura para leer {name} del proyecto. Respondé únicamente con su contenido.";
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
            var exact = result.RootElement.GetProperty("answer").GetString() == token;
            AppPaths.AtomicWrite(Path.Combine(folder, "lectura.json"),
                JsonSerializer.Serialize(new { tools, errors, exact, paired, elapsedMs = watch.ElapsedMilliseconds }));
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
