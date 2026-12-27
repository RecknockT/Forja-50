using System.Diagnostics;
using System.Text.Json;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class MainWindow
{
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
