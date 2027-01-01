using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;

namespace MiIALocal.Core;

public enum AjaxMode { Automatic, Mixed, Cpu }

// Presupuesto de capas, no consumo medido. La lectura global incluye el propio Ajax.
internal sealed class AjaxBalance(AjaxMode mode, int budget, long started)
{
    private int direction;
    private long since;
    public static int Capacity(AjaxMode mode) => mode switch
    {
        AjaxMode.Automatic => 8192,
        AjaxMode.Mixed => 4096,
        _ => 0
    };

    public int? Observe(long freeGpu, long freeRam, long freeCommit, bool busy, long now)
    {
        var available = Math.Min(freeRam, freeCommit);
        var reduce = freeGpu < 1024 && budget > 0;
        var increase = freeGpu >= (budget == 0 ? 4096 : 3072) && budget < Capacity(mode);
        // Reservar margen para las capas que pasarían a RAM. Nunca forzar un cambio sin espacio.
        var target = reduce ? Math.Max(0, budget - 2048) :
            increase ? Math.Min(Capacity(mode), budget + (int)freeGpu - 1536) : budget;
        if (target < 1536) target = 0;
        var next = Math.Sign(target - budget);
        if (busy || freeGpu < 0 || available < 1024 + Math.Max(0, budget - target)) next = 0;
        if (next != direction)
        {
            direction = next;
            since = now;
        }
        if (next == 0) return null;
        var delay = reduce ? 4000 : available < 4096 ? 8000 : 20000;
        if (now - since < delay || now - started < (reduce ? 8000 : 30000)) return null;
        return target;
    }
}

public sealed class AjaxAssistant : IAsyncDisposable
{
    internal static readonly DownloadOptions TransferOptions = new(Connections: 16);
    private const string Source = "https://huggingface.co/pewdsiepie/Ajax-9B-GGUF/resolve/9b5d7f1e836ebf8c3d1061264aedfb482ced73ed/";
    internal static readonly DownloadAsset Model = new("ajax-q4", "Ajax 9B", Source + "ajax-base-Q4_K_M.gguf",
        "0484bdb9ce47c5ffc3f2bdee86c1a7a6a91ae3b31a1563baf73d707160b63723", "ajax-base-Q4_K_M.gguf", 5780098720);
    internal static readonly DownloadAsset Adapter = new("ajax-lora", "Adaptador de Ajax", Source + "ajax-adapter-f32.gguf",
        "9829109f27c7cd01a9ab11e3e9a1a4d8ed1b000d776d373aad05aec43428184f", "ajax-adapter-f32.gguf", 346260896);
    // Mismo paquete CPU verificado, con instalación y proceso independientes.
    internal static readonly DownloadAsset Engine = GromiLight.Engine with { Id = "assistant-" + GromiLight.Engine.Id };
    private readonly OwnedProcess server;
    private readonly HttpClient client;
    public bool Alive => !server.HasExited;
    public string Device { get; }
    private sealed record Prepared(AppPaths Local, string Folder, int Index, AjaxMode Mode);
    private readonly Prepared prepared;
    private readonly AjaxBalance balance;
    private AjaxAssistant(OwnedProcess process, HttpClient http, Prepared setup, int budget)
    {
        (server, client, prepared) = (process, http, setup);
        balance = new(setup.Mode, budget, Environment.TickCount64);
        Device = budget == 0 ? "CPU" : $"GPU + RAM · objetivo {budget / 1024d:0.#} GiB de VRAM";
    }

    public int? SuggestBudget(int index, long freeMiB, bool busy)
    {
        if (index != prepared.Index || prepared.Mode == AjaxMode.Cpu) return null;
        var memory = HardwareDetector.AvailableMemoryMiB();
        return balance.Observe(freeMiB, memory.FreeRam, memory.FreeCommit, busy, Environment.TickCount64);
    }

    private static string DirectoryFor(AppPaths paths, AppSettings settings) =>
        Path.Combine(paths.ModelDirectoryPath(settings), "Ajax-9B");
    private static DownloadAsset[] Components(AjaxMode mode) => mode == AjaxMode.Cpu ? [Engine] : [InklingProfile.Engine, InklingProfile.Cuda, Engine];
    private static AppPaths PrivatePaths(AppPaths paths) => new(Path.Combine(paths.Root, "assistant", "ajax"));
    // llama.cpp recibe el margen libre deseado, no la cantidad de memoria a ocupar.
    internal static int? FitMargin(AjaxMode mode, long freeMiB) =>
        mode == AjaxMode.Cpu || freeMiB < 3072 ? null :
        mode == AjaxMode.Mixed ? (int)Math.Max(1536, freeMiB - 4096) : 1536;

    public static long MissingBytes(AppPaths paths, AppSettings settings, AjaxMode mode)
    {
        var local = PrivatePaths(paths);
        return new[] { Model, Adapter }.Where(a => !Present(Path.Combine(DirectoryFor(paths, settings), a.FileName), a))
            .Concat(Components(mode).Where(a => !Present(Path.Combine(local.Downloads, a.FileName), a)))
            .Sum(a => a.Bytes ?? 0);
    }
    private static bool Present(string file, DownloadAsset asset) => File.Exists(file) && new FileInfo(file).Length == asset.Bytes;

    internal static string[] Arguments(string folder, int port, string key, int? gpu, int? margin) =>
        ["--model", Path.Combine(folder, Model.FileName), "--lora", Path.Combine(folder, Adapter.FileName),
         "--alias", "ajax", "--host", "127.0.0.1", "--port", port.ToString(), "--api-key", key, "--no-ui",
         "--ctx-size", "8192", "--parallel", "1", "--jinja", "--n-gpu-layers", gpu.HasValue ? "auto" : "0",
         .. gpu.HasValue ? new[] { "--device", $"CUDA{gpu}", "--fit", "on",
             "--fit-target", margin!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), "--flash-attn", "on" }
             : new[] { "--fit", "off" },
         "--threads", "4",
         "--threads-batch", "4", "--poll", "0", "--poll-batch", "0", "--reasoning", "off", "--cache-ram", "0"];

    public static async Task<AjaxAssistant> StartAsync(AppPaths paths, AppSettings settings, HttpClient downloads,
        AjaxMode mode, IProgress<PreparationProgress> progress, CancellationToken ct)
    {
        var hardware = await HardwareDetector.DetectAsync(ct);
        if (hardware.SelectedGpu is not { IsSupported: true, IsRtx4080: false, HasRequiredMemory: true } || hardware.Problem != null)
            throw new InvalidOperationException("Ajax requiere el perfil de escritorio RTX 5070 Ti, 5080 o 3090.");
        var folder = DirectoryFor(paths, settings);
        var local = PrivatePaths(paths);
        var downloader = new VerifiedDownloader(downloads, TransferOptions);
        foreach (var asset in new[] { Model, Adapter })
            await downloader.DownloadAsync(asset, Path.Combine(folder, asset.FileName), progress, ct);
        await new Provisioner(local, downloader).PrepareComponentsAsync(Components(mode), progress, ct);
        return await LaunchAsync(new(local, folder, hardware.SelectedGpu.Index, mode), AjaxBalance.Capacity(mode), progress, ct);
    }

    public async Task<AjaxAssistant> ReloadAsync(int target, IProgress<PreparationProgress> progress, CancellationToken ct)
    {
        await DisposeAsync();
        try { return await LaunchAsync(prepared, target, progress, ct); }
        catch (Exception ex) when (target > 0 && !ct.IsCancellationRequested &&
            ex is IOException or InvalidOperationException or TimeoutException)
        {
            progress.Report(new("No se pudo ajustar la GPU. Probando en CPU…"));
            return await LaunchAsync(prepared, 0, progress, ct);
        }
    }

    private static async Task<AjaxAssistant> LaunchAsync(Prepared setup, int target,
        IProgress<PreparationProgress> progress, CancellationToken ct)
    {
        var (local, folder, index, mode) = setup;
        ct.ThrowIfCancellationRequested();
        var free = target == 0 ? 0 : (await HardwareDetector.ReadMemoryAsync(index, ct)).FreeMiB;
        var memory = HardwareDetector.AvailableMemoryMiB();
        var margin = FitMargin(mode, free);
        var budget = margin.HasValue ? Math.Min(target, (int)free - margin.Value) : 0;
        if (budget < 1536) budget = 0;
        if (budget == 0) margin = null;
        else if (target < AjaxBalance.Capacity(mode)) margin = (int)free - budget;
        var gpu = margin.HasValue;
        var required = Math.Max(2048, 8192 - budget + (gpu ? 1024 : 0));
        if (Math.Min(memory.FreeRam, memory.FreeCommit) < required)
            throw new InvalidOperationException($"Ajax requiere {required:N0} MiB de RAM libre y margen de memoria comprometida con este reparto.");
        progress.Report(new(gpu ? "Ajustando las capas de Ajax a la VRAM disponible…" : "Cargando Ajax en CPU…"));
        var port = RuntimeSupervisor.FreePort();
        var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var directory = Path.Combine(local.Runtime, gpu ? InklingProfile.Engine.Id : Engine.Id);
        var process = OwnedProcess.Start(Path.Combine(directory, "llama-server.exe"), Arguments(folder, port, key, gpu ? index : null, margin),
            directory, Path.Combine(local.Logs, "assistant-ajax"), gpu ? new Dictionary<string,string>
            { ["PATH"] = local.InklingCudaDirectory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH") } : null);
        var http = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{port}/"), Timeout = TimeSpan.FromMinutes(3),
            MaxResponseContentBufferSize = 1024 * 1024
        };
        try
        {
            await process.WaitForReadyAsync(http, new Uri(http.BaseAddress, "health"), "Bearer " + key, TimeSpan.FromMinutes(3), ct);
            ct.ThrowIfCancellationRequested();
            http.DefaultRequestHeaders.Authorization = new("Bearer", key);
            return new(process, http, setup, budget);
        }
        catch { http.Dispose(); await process.DisposeAsync(); throw; }
    }

    public Task<string> ReplyAsync(IReadOnlyList<(string User, string Reply)> history, string prompt, CancellationToken ct) =>
        SendAsync(client, history, prompt, ct);

    internal static async Task<string> SendAsync(HttpClient http, IReadOnlyList<(string User, string Reply)> history,
        string prompt, CancellationToken ct)
    {
        var messages = new List<object> { new { role = "system", content = "Sos el asistente personal local de Forja. Respondé en español claro. Solo tenés acceso a este chat, sin internet ni herramientas." } };
        var budget = 5200 - System.Text.Encoding.UTF8.GetByteCount(prompt);
        var recent = new Stack<(string User, string Reply)>();
        foreach (var turn in history.Reverse())
        {
            budget -= System.Text.Encoding.UTF8.GetByteCount(turn.User + turn.Reply) + 64;
            if (budget < 0) break;
            recent.Push(turn);
        }
        foreach (var turn in recent)
        {
            messages.Add(new { role = "user", content = turn.User });
            messages.Add(new { role = "assistant", content = turn.Reply });
        }
        messages.Add(new { role = "user", content = prompt });
        using var response = await http.PostAsJsonAsync("v1/chat/completions",
            new { model = "ajax", messages, max_tokens = 1536, stream = false }, ct);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
        var text = body.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString();
        return string.IsNullOrWhiteSpace(text) ? throw new InvalidDataException("Ajax devolvió una respuesta vacía.") : text.Trim();
    }

    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        await server.DisposeAsync();
    }
}
