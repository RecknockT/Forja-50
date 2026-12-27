using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MiIALocal.Core;

public sealed class ContextProbe
{
    public long PeakRam { get; private set; }
    public long PeakVram { get; private set; }
    public long FreeVram { get; private set; } = long.MaxValue;
    public long FreeRam { get; private set; } = long.MaxValue;
    public int Samples { get; private set; }
    public int Input { get; private set; }
    public int Output { get; private set; }
    public bool ReadImage { get; private set; }
    public bool ReadKeys { get; private set; }
    public double Seconds { get; private set; }
    public string? Interrupted { get; private set; }

    internal bool Sample(GpuMemorySample gpu, (long Used, long Free) ram)
    {
        PeakRam = Math.Max(PeakRam, ram.Used);
        PeakVram = Math.Max(PeakVram, gpu.UsedMiB);
        FreeVram = Math.Min(FreeVram, gpu.FreeMiB);
        FreeRam = Math.Min(FreeRam, ram.Free);
        Samples++;
        Interrupted ??= FreeVram < 768 ? "Corte preventivo por VRAM." :
            FreeRam < 2048 ? "Corte preventivo por RAM." : null;
        return Interrupted == null;
    }

    private async Task MonitorAsync(int index, CancellationTokenSource stop)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("nvidia-smi",
                $"--id={index} --query-gpu=memory.total,memory.used,memory.free --format=csv,noheader,nounits -lms 100")
                { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })
                ?? throw new IOException("No se pudo iniciar la medición.");
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                    deadline.CancelAfter(TimeSpan.FromSeconds(5));
                    var line = await process.StandardOutput.ReadLineAsync(deadline.Token)
                        ?? throw new IOException("Se interrumpió la medición.");
                    if (!Sample(HardwareDetector.ParseMemory(line), HardwareDetector.RamSample()))
                    {
                        stop.Cancel();
                        return;
                    }
                }
            }
            finally { if (!process.HasExited) process.Kill(); }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception)
        {
            Interrupted = "No se pudo mantener la medición de memoria de NVIDIA y Windows.";
            stop.Cancel();
        }
    }

    internal static string History(int context)
    {
        var text = new StringBuilder("Recuperá las tres CLAVE en orden y el número de la imagen. Respondé solo con los cuatro datos.\n");
        var count = context * 94 / 1300;
        var random = new Random(503);
        for (var i = 0; i < count; i++)
        {
            if (i == 4 || i == count / 2 || i == count - 5)
                text.AppendLine(i == 4 ? "CLAVE LIMA728" : i == count / 2 ? "CLAVE DELTA194" : "CLAVE ZULU526");
            else text.Append("event ").Append(i % 10000).Append(" status ").Append(random.Next(100, 999)).Append(" ok\n");
        }
        return text.ToString();
    }

    internal void Evaluate(JsonElement response, string number)
    {
        var usage = response.GetProperty("usage");
        Input = usage.GetProperty("prompt_tokens").GetInt32();
        Output = usage.GetProperty("completion_tokens").GetInt32();
        var answer = response.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
        ReadImage = answer.Contains(number, StringComparison.Ordinal);
        var first = answer.IndexOf("LIMA728", StringComparison.Ordinal);
        var second = answer.IndexOf("DELTA194", StringComparison.Ordinal);
        ReadKeys = first >= 0 && second > first && answer.IndexOf("ZULU526", StringComparison.Ordinal) > second;
    }

    public async Task RunAsync(AppPaths paths, AppSettings settings, string png, string number,
        IProgress<string> progress, CancellationToken ct)
    {
        if (settings.EngineMode != EngineMode.Basalt || !settings.LicenseAccepted)
            throw new InvalidOperationException("Prepará Basalt y aceptá las licencias primero.");
        var hardware = await HardwareDetector.DetectAsync(ct);
        var gpu = hardware.SelectedGpu;
        var context = settings.ContextTokens;
        var minimum = BasaltProfile.MinimumFreeFor(context);
        if (gpu is null || gpu.IsRtx3090 || hardware.Problem != null || gpu.FreeMiB < minimum)
            throw new InvalidOperationException($"Se necesita una RTX 50 compatible con {minimum:N0} MiB de VRAM libres.");
        BasaltProfile.CheckMemory(context, hardware);
        using var downloadClient = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        await new Provisioner(paths, new VerifiedDownloader(downloadClient)).EnsureBasaltAsync(settings, ct);
        var path = paths.ActiveModelPath(settings);
        progress.Report("Verificando Qwen4…");
        if (!await VerifiedDownloader.MatchesAsync(path, ReleaseProfile.ModelFor(settings), ct))
            throw new InvalidDataException("Revisá el modelo con Preparar IA.");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stop.CancelAfter(TimeSpan.FromMinutes(12));
        var token = stop.Token;
        var monitor = MonitorAsync(gpu.Index, stop);
        try
        {
            token.ThrowIfCancellationRequested();
            var port = RuntimeSupervisor.FreePort();
            var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
                { BaseAddress = new Uri($"http://127.0.0.1:{port}/"), Timeout = Timeout.InfiniteTimeSpan };
            progress.Report("Midiendo el arranque de Basalt…");
            await using var model = RuntimeSupervisor.LaunchBasalt(paths, path, gpu.Index, context, port, key,
                Path.Combine(paths.Logs, $"prueba-{DateTime.Now:yyyyMMdd-HHmmss}"), settings.BasaltRecovery);
            await BasaltProfile.WaitForModelAsync(model, client, port, key, token);
            client.DefaultRequestHeaders.Authorization = new("Bearer", key);
            progress.Report($"Probando {context / 1024}K con una imagen y un registro sintético…");
            var content = new object[] { new { type = "text", text = History(context) },
                new { type = "image_url", image_url = new { url = "data:image/png;base64," + png } } };
            var timer = Stopwatch.StartNew();
            using var response = await client.PostAsJsonAsync("v1/chat/completions", new
            {
                model = QwenPlannerProfile.ModelId, messages = new[] { new { role = "user", content } },
                max_tokens = 2048, temperature = 0, stream = false
            }, token);
            response.EnsureSuccessStatusCode();
            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(token), cancellationToken: token);
            Seconds = timer.Elapsed.TotalSeconds;
            Evaluate(json.RootElement, number);
            await Task.Delay(300, token);
        }
        catch (Exception) when (Interrupted != null && !ct.IsCancellationRequested)
        {
            // El monitor ya registró el motivo del corte.
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            Interrupted ??= "Se agotó el tiempo de prueba.";
        }
        catch (Exception error) when (!ct.IsCancellationRequested && error is IOException or HttpRequestException or TimeoutException or JsonException or InvalidOperationException or KeyNotFoundException)
        {
            Interrupted = $"Prueba incompleta ({error.GetType().Name}). Revisá el registro del motor.";
        }
        finally
        {
            stop.Cancel();
            await monitor;
        }
    }

    public string Report(int context)
    {
        var result = Interrupted ?? (Samples > 0 && Input >= context * 0.90 && ReadImage && ReadKeys
            ? "Prueba superada." : "Prueba inconclusa. Revisá los datos o elegí un contexto menor.");
        return $"{result}\nBasalt · {context / 1024}K · KV INT8 · DFlash 2 · visión dinámica\n" +
            $"Entrada: {Input:N0} tokens · salida: {Output:N0} · consulta: {Seconds:N1} s\n" +
            $"Imagen: {(ReadImage ? "correcta" : "sin verificar")} · claves: {(ReadKeys ? "correctas" : "sin verificar")}\n" +
            (Samples == 0 ? "Sin muestras." :
            $"Pico de RAM: {PeakRam:N0} MiB · libre mínima: {FreeRam:N0} MiB\n" +
            $"Pico de VRAM: {PeakVram:N0} MiB · libre mínima: {FreeVram:N0} MiB\n" +
            $"Objetivo de 500 MiB libres: {(FreeVram >= 500 ? "cumplido en las muestras" : "no cumplido")} · {Samples:N0} muestras");
    }
}
