using System.Net.Http.Json;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace MiIALocal.Core;

public sealed partial class GromiLight : IAsyncDisposable
{
    internal const string Alias = "gromi-chat";
    private const string Zip = "llama-b13917-bin-win-cpu-x64.zip";
    private const string FileName = "Qwen3-4B-Instruct-2507-Q4_K_M.gguf";
    internal static readonly DownloadAsset Engine = new("gromi-cpu-b13917", "Motor de chat para CPU",
        "https://github.com/ggml-org/llama.cpp/releases/download/b13917/" + Zip,
        "88701dae03fec034350d3a901ef7259d150e06483713979a329d5c52bb65a0f7", Zip, 27849640);
    internal static readonly DownloadAsset Model = new("gromi-qwen3", "Qwen3 4B-Instruct-2507 para Gromi",
        "https://huggingface.co/unsloth/Qwen3-4B-Instruct-2507-GGUF/resolve/a06e946bb6b655725eafa393f4a9745d460374c9/" + FileName,
        "3605803b982cb64aead44f6c1b2ae36e3acdb41d8e46c8a94c6533bc4c67e597", FileName, 2497281120);
    internal static readonly DownloadAsset Small = new("gromi-qwen3-small", "Qwen3 1,7B para juegos",
        "https://huggingface.co/unsloth/Qwen3-1.7B-GGUF/resolve/d7f544eead698dbd1f15126ef60b45a1e1933222/Qwen3-1.7B-Q4_K_M.gguf",
        "b139949c5bd74937ad8ed8c8cf3d9ffb1e99c866c823204dc42c0d91fa181897", "Qwen3-1.7B-Q4_K_M.gguf", 1107409472);

    private readonly AppPaths paths;
    private readonly string directory;
    private readonly HttpClient downloads;
    private readonly CancellationTokenSource stop = new();
    private readonly SemaphoreSlim gate = new(1, 1);
    private GromiBridge? bridge;
    private Forjita? forjita;
    private CancellationTokenSource? forjitaStop;
    private readonly SemaphoreSlim connectorLock = new(1, 1);
    private bool supportsForjita;
    private Task loop = Task.CompletedTask;
    private OwnedProcess? server;
    private HttpClient? client;
    private int game;
    private bool gpu;
    private bool allowGpu;
    private volatile bool failed;
    private volatile string status = "Preparando Gromi";
    public string Status => viewing ? "Leyendo imagen…" : (visionReady ? status + " · Visión" : status)
        + (forjita == null ? "" : " · Forjita " + forjita.Status);
    public bool HasExited => failed;
    public bool Recovering => suspended && status.StartsWith("Motor interrumpido",StringComparison.Ordinal);
    internal int ProcessId => server!.Id;
    public int? WorkerId => server?.Id;
    public int? VisionId => cachedVision?.server?.Id;
    private volatile bool suspended;
    public bool CanSuspend => !failed && !suspended && gate.CurrentCount!=0 && server!=null;

    public async Task SuspendIdleAsync()
    {
        if (!CanSuspend || !gate.Wait(0)) return;
        try
        {
            if (stop.IsCancellationRequested || suspended) return;
            suspended=true;
            status="En suspensión · Se reactiva con el próximo mensaje";
            await UnloadAsync();
        }
        finally { gate.Release(); }
    }
    private GromiLight(AppPaths paths, string directory, HttpClient http)
    {
        this.paths = paths;
        this.directory = directory;
        downloads = http;
    }

    internal static string? MemoryProblem(long freeRam, long freeCommit)
    {
        if (freeRam < 6144) return $"Faltan {6144 - freeRam:N0} MiB de RAM libre para el chat de Gromi.";
        if (freeCommit < 3072) return $"Faltan {3072 - freeCommit:N0} MiB de margen de memoria comprometible en Windows para Gromi.";
        return null;
    }

    private static void CheckMemory()
    {
        var (ram, commit) = HardwareDetector.AvailableMemoryMiB();
        if (MemoryProblem(ram, commit) is string problem) throw new InsufficientMemoryException(problem);
    }

    internal static bool UseGpu(int game, long freeVram, long freeCommit) =>
        game == 0 && freeVram >= (AmdEdition.Enabled ? 5632 : 7168) && freeCommit >= 6144;

    public static bool NeedsDownload(AppPaths paths, AppSettings settings) =>
        (settings.GromiAllowGpu || settings.GromiGameVisionGpu && settings.GromiVisionEnabled ? AmdEdition.Components.Prepend(Engine)
            : new[] { Engine })
            .Any(a => !File.Exists(Path.Combine(paths.Downloads, a.FileName))) ||
        new[] { Model, Small }.Any(a => !File.Exists(Path.Combine(paths.ModelDirectoryPath(settings), a.FileName)));

    public static Task<GromiLight> StartAsync(AppPaths paths, AppSettings settings, HttpClient http,
        IProgress<PreparationProgress>? progress, CancellationToken ct, bool vision = false) =>
        StartAsync(paths, settings, http, progress, ct, GromiBridge.PipeName, vision);

    internal static async Task<GromiLight> StartAsync(AppPaths paths, AppSettings settings, HttpClient http,
        IProgress<PreparationProgress>? progress, CancellationToken ct, string pipeName, bool vision = false)
    {
        if (AmdEdition.Enabled && (await HardwareDetector.DetectAsync(ct)).Problem is string problem)
            throw new InvalidOperationException(problem);
        var light = new GromiLight(paths, paths.ModelDirectoryPath(settings), http)
            { allowGpu = settings.GromiAllowGpu, gameVisionGpu = settings.GromiGameVisionGpu };
        try
        {
            if (vision) await light.PrepareVisionAsync(progress, ct);
            await light.LoadAsync(GromiGame.Game(), progress, ct);
            light.bridge = new GromiBridge(pipeName, light.SendAsync);
            light.supportsForjita = vision && pipeName == GromiBridge.PipeName;
            await light.ReloadForjitaAsync();
            light.loop = Task.Run(light.WatchAsync);
            return light;
        }
        catch { await light.DisposeAsync(); throw; }
    }

    private async Task LoadAsync(int id, IProgress<PreparationProgress>? progress, CancellationToken ct)
    {
        status = "Cambiando perfil";
        await UnloadAsync();
        CheckMemory();
        game = id;
        var asset = game == 0 ? Model : Small;
        var downloader = new VerifiedDownloader(downloads, new DownloadOptions(Connections: 2));
        var provisioner = new Provisioner(paths, downloader);
        var file = Path.Combine(directory, asset.FileName);
        progress?.Report(new("Verificando " + asset.Name));
        if (!await ModelIntegrity.VerifyAsync(paths, file, asset, ct))
            await downloader.DownloadAsync(asset, file, progress, ct);
        gpu = false;
        if (game == 0 && allowGpu)
        {
            try
            {
                var card = (await HardwareDetector.DetectAsync(ct)).SelectedGpu;
                gpu = card?.Index == 0 && UseGpu(game, card.FreeMiB, HardwareDetector.AvailableMemoryMiB().FreeCommit);
            }
            catch (IOException) { }
        }
        if (gpu)
        {
            try
            {
                await provisioner.PrepareComponentsAsync(AmdEdition.Components, progress, ct);
                if (GromiGame.Game() == 0)
                {
                    CheckMemory();
                    await LaunchAsync(AmdEdition.Server(paths), file, ct);
                    status = AmdEdition.Enabled ? "4B · Vulkan" : "4B · GPU";
                    return;
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is IOException or InvalidOperationException
                or System.ComponentModel.Win32Exception or TimeoutException or HttpRequestException or InvalidDataException)
            { await UnloadAsync(); }
            gpu = false;
        }
        await provisioner.PrepareComponentsAsync([Engine], progress, ct);
        CheckMemory();
        await LaunchAsync(Path.Combine(paths.Runtime, Engine.Id, "llama-server.exe"), file, ct);
        status = game == 0 ? "4B · CPU" : "1,7B · Juego";
    }

    private async Task LaunchAsync(string exe, string file, CancellationToken ct,
        string? projector = null, bool detailed = false)
    {
        ct.ThrowIfCancellationRequested();
        var port = RuntimeSupervisor.FreePort();
        var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var threads = game == 0 ? "2" : "1";
        string[] extra = projector == null ? [] : ["--mmproj", projector, .. gpu ? Array.Empty<string>() : new[] { "--no-mmproj-offload" },
            "--no-warmup", "--image-max-tokens", detailed ? "1344" : "384"];
        string[] device = gpu && AmdEdition.Enabled ? ["--device", await AmdEdition.DeviceAsync(exe, ct)] : [];
        server = OwnedProcess.Start(exe,
            ["--model", file, "--alias", Alias, "--host", "127.0.0.1", "--port", port.ToString(),
             "--api-key", key, "--no-ui", "--ctx-size", "8192", "--parallel", "1",
             "--no-repack", "--batch-size", "256", "--ubatch-size", gpu && game != 0 ? "32" : "128", "--cache-ram", "0",
             "--temp", "0.7", "--top-p", "0.8", "--top-k", "20",
             "--threads", threads, "--threads-batch", threads, "--poll", "0", "--poll-batch", "0",
             "--n-gpu-layers", !gpu ? "0" : partialVision ? "8" : "99", "--reasoning", "off", .. device, .. extra],
            Path.GetDirectoryName(exe)!, Path.Combine(paths.Logs, projector == null ? "gromi-light" : "gromi-vision"),
            gpu && !AmdEdition.Enabled ? new Dictionary<string,string> { ["PATH"] = paths.InklingCudaDirectory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH") } : null);
        using var process = Process.GetProcessById(server.Id);
        process.PriorityClass = ProcessPriorityClass.BelowNormal;
        var limit = GromiGame.CpuLimit(game);
        if (limit != 0) server.SetCpuLimit(limit);
        client = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{port}/"),
            Timeout = TimeSpan.FromSeconds(180), MaxResponseContentBufferSize = 1024 * 1024
        };
        await server.WaitForReadyAsync(client, new Uri(client.BaseAddress, "health"), "Bearer " + key, TimeSpan.FromMinutes(2), ct, fastStartup: true);
        ct.ThrowIfCancellationRequested();
        client.DefaultRequestHeaders.Authorization = new("Bearer", key);
        if (game != 0)
        {
            if (OperatingSystem.IsWindows() && Environment.ProcessorCount == 16 && (process.ProcessorAffinity & (1 << 14)) != 0)
                process.ProcessorAffinity = 1 << 14;
        }
    }

    private async Task<byte[]> SendAsync(JsonArray messages, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (suspended && !failed)
            {
                using var resume=CancellationTokenSource.CreateLinkedTokenSource(ct,stop.Token);
                try
                {
                    await LoadAsync(GromiGame.Game(),null,resume.Token);
                    suspended=false;
                }
                catch
                {
                    await UnloadAsync();
                    status="En suspensión · Reintentar cuando haya memoria";
                    throw;
                }
            }
            if (failed || client == null) throw new IOException("Gromi no está disponible.");
            if (messages[^1]!["content"] is JsonArray picture)
                return await ViewAsync(messages, picture, ct);
            PrepareMessages(messages, game != 0);
            using var response = await client.PostAsJsonAsync("v1/chat/completions",
                new { model = Alias, messages, max_tokens = game == 0 ? 512 : 256, stream = false }, ct);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsByteArrayAsync(ct);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task WatchAsync()
    {
        int inactive = 0;
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            while (await timer.WaitForNextTickAsync(stop.Token))
            {
                if (suspended) continue;
                var id = GromiGame.Game();
                inactive = id == 0 ? inactive + 1 : 0;
                if (!gate.Wait(0)) continue;
                try
                {
                    if (suspended) continue;
                    if (server == null || server.HasExited)
                    {
                        suspended=true;
                        status="Motor interrumpido · Se reactivará con el próximo mensaje";
                        await UnloadAsync();
                        continue;
                    }
                    if (id != game && (id != 0 || inactive >= 15)) await LoadAsync(id, null, stop.Token);
                    else if (cachedVision != null && await ShouldReleaseVisionAsync(stop.Token)) await ReleaseVisionAsync();
                }
                finally { gate.Release(); }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception) { failed = true; }
    }

    private async Task UnloadAsync()
    {
        await ReleaseVisionAsync();
        client?.Dispose();
        client = null;
        var previous = server;
        server = null;
        if (previous != null) await previous.DisposeAsync();
    }

    public async Task ReloadForjitaAsync()
    {
        if (!supportsForjita) return;
        await connectorLock.WaitAsync();
        try
        {
            forjitaStop?.Cancel();
            if (forjita != null) await forjita.Completion;
            forjitaStop?.Dispose();
            forjita = null;
            forjitaStop = null;
            if (stop.IsCancellationRequested) return;
            forjitaStop = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            forjita = Forjita.Start(paths, SendAsync, forjitaStop.Token);
        }
        finally { connectorLock.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        try { if (bridge != null) await bridge.DisposeAsync(); }
        finally
        {
            await ReloadForjitaAsync();
            await loop;
            await UnloadAsync();
            stop.Dispose();
            gate.Dispose();
        }
    }

    internal static void PrepareMessages(JsonArray messages, bool gaming = false)
    {
        // Keep recent turns within a conservative byte budget, including template overhead.
        var remaining = 7200;
        var instruction = gaming
            ? "Sos un compañero de chat en Gromi. Contestá en el idioma del usuario, sin introducción. Por defecto usá una frase corta. Si piden más, seguí el formato y la extensión solicitados. Sé empático, respetá los datos de la conversación y evitá repetir la pregunta. Solo texto, sin acceso al juego ni a archivos."
            : "Sos un compañero de chat en Gromi. Respondé en el idioma del usuario, con naturalidad, sin repetir ideas. Da una respuesta directa y breve salvo que pidan más detalle. Si te piden solo un dato, devolvé el dato exacto sin punto final, adornos ni explicación. No tenés acceso a herramientas, archivos ni al juego.";
        if (messages[0]!["role"]!.ToString() == "system")
        {
            var system = messages[0]!["content"]!.GetValue<string>();
            messages.RemoveAt(0);
            var bytes = System.Text.Encoding.UTF8.GetBytes(system);
            var count = Math.Min(bytes.Length, 2048);
            while (count < bytes.Length && (bytes[count] & 0xc0) == 0x80) count--;
            instruction += "\n" + System.Text.Encoding.UTF8.GetString(bytes, 0, count);
            remaining -= count;
        }
        for (int i = messages.Count - 1; i >= 0; i--)
        {
            var item = messages[i]!;
            var content = item["content"]!.GetValue<string>();
            var bytes = System.Text.Encoding.UTF8.GetByteCount(content);
            if (bytes + 32 > remaining)
            {
                if (i == messages.Count - 1)
                {
                    var utf8 = System.Text.Encoding.UTF8.GetBytes(content);
                    int start = bytes - remaining + 32;
                    while ((utf8[start] & 0xc0) == 0x80) start++;
                    item["content"] = System.Text.Encoding.UTF8.GetString(utf8.AsSpan(start));
                }
                else messages.RemoveAt(i);
                while (i-- > 0) messages.RemoveAt(0);
                break;
            }
            remaining -= bytes + 32;
        }
        messages.Insert(0, new JsonObject { ["role"] = "system", ["content"] = instruction });
    }

}
