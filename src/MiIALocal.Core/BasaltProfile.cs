using System.Globalization;
using System.Text.Json;

namespace MiIALocal.Core;

public static class BasaltProfile
{
    // Basalt also returns progress with HTTP 503 while its blocking /load request is in flight.
    public static async Task<double?> ReadLoadPercentAsync(HttpClient client, int port, string key, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/health");
        request.Headers.Authorization = new("Bearer", key);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(1));
        try
        {
            using var result = await client.SendAsync(request, timeout.Token);
            if (!result.IsSuccessStatusCode && result.StatusCode != System.Net.HttpStatusCode.ServiceUnavailable) return null;
            using var json = JsonDocument.Parse(await result.Content.ReadAsStringAsync(timeout.Token));
            var body = json.RootElement;
            return body.ValueKind == JsonValueKind.Object &&
                body.TryGetProperty("loading", out var loading) && loading.ValueKind == JsonValueKind.True &&
                body.TryGetProperty("percent", out var value) && value.ValueKind == JsonValueKind.Number &&
                value.TryGetDouble(out var percent) && percent is >= 0 and <= 100 ? percent : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException) { return null; }
    }

    public static Task WaitForModelAsync(OwnedProcess process, HttpClient client, int port, string key, CancellationToken ct)
    {
        var health = new Uri($"http://127.0.0.1:{port}/health");
        var requested = false;
        return process.WaitForReadyAsync(client, health, "Bearer " + key, TimeSpan.FromMinutes(4), ct,
            ready: async (response, token) =>
            {
                // The HTTP server can accept requests before the weights are resident.
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
                var state = json.RootElement;
                if (state.GetProperty("loading").GetBoolean()) return false;
                if (state.GetProperty("loaded").GetBoolean()) return true;
                if (!requested)
                {
                    using var load = new HttpRequestMessage(HttpMethod.Post, new Uri(health, "/load"));
                    load.Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
                    load.Headers.Authorization = new("Bearer", key);
                    using var result = await client.SendAsync(load, token);
                    if (!result.IsSuccessStatusCode)
                        throw new IOException($"Basalt no pudo cargar el modelo (HTTP {(int)result.StatusCode}). Revisá Diagnóstico.");
                    requested = true;
                }
                return false;
            });
    }

    public const string ModelName = "Qwen4-35B-A3B · Basalt NVFP4 + DFlash 2";
    public const int MinimumRamMiB = 19 * 1024;
    public const int Automatic128VramMiB = 14000;
    public static int MinimumFreeFor(int context) => Expanded(context) ? 14000 : 13824;
    public const int ReserveMiB = 1050;
    internal const string DirectoryName = "basalt-v0.11.0-windows-x64";
    internal const string RecoveryDirectory = "basalt-v0.10.0-windows-x64";
    private const string Archive = "basalt-forja-0.11.0-r1-win-x64.zip";
    public static readonly DownloadAsset Engine = new("basalt-0.11.0-r1", "Basalt 0.11.0 optimizado",
        "https://github.com/RecknockT/Forja-50/releases/download/basalt-forja-0.11.0-r1/" + Archive,
        "7561cc584339bb91dcd8c57b8ca2b610711200f346a465fd4ea64578f9893a6a", Archive, 96073976);
    public static readonly DownloadAsset Recovery = new("basalt-0.10.0", "Basalt 0.10.0",
        "https://github.com/jesdga95/basalt/releases/download/v0.10.0/" + RecoveryDirectory + ".zip",
        "4b73a23ae413702caa71bf60c27fcbc089a5cdb1756b135b4dc9d1ab848a19b6", RecoveryDirectory + ".zip", 98286673);
    public static readonly DownloadAsset Model = new("basalt-qwen4", ModelName,
        "https://huggingface.co/jesdga/Qwen4-35B-A3B-Basalt/resolve/e986e975935d96b01f491dd9f9bf4ca9dce112d5/Qwen4-35B-A3B-NVFP4.basalt",
        "09bc931b1a7b8e2544fcc2b9d8c567f72e778fd4b4cbad0d7c21f7a74e3d07c0", "Qwen4-35B-A3B-NVFP4.basalt", 34384266513);

    public const string AlternativePage = "https://huggingface.co/hoidhxd/Qwen4-35B-A3B-Uncensored-Basalt";
    public static readonly DownloadAsset Uncensored = new("basalt-qwen4-uncensored", "Qwen4 Uncensored · Basalt NVFP4 + DFlash 2",
        AlternativePage + "/resolve/349609262df52b44186de0c09f653e42537bcbf0/Qwen4-35B-A3B-Uncensored-NVFP4.basalt",
        "61b0479de6b665c3f9d1a617cbda6ab16a79f1932c9821eb2d89e156869122ef", "Qwen4-35B-A3B-Uncensored-NVFP4.basalt", 34384266248);

    internal static readonly DownloadAsset[] Packages =
    [
        ReleaseProfile.EmbeddedPython,
        new("basalt-colorama", "Basalt · colorama", "https://files.pythonhosted.org/packages/d1/d6/3965ed04c63042e047cb6a3e6ed1a63a35087b6a609aa3a15ed8ac56c221/colorama-0.4.6-py2.py3-none-any.whl",
            "4f1d9991f5acc0ca119f9d443620b77f9d6b33703e51011c16baf57afb285fc6", "colorama-0.4.6-py2.py3-none-any.whl", 25335),
        new("basalt-jinja2", "Basalt · jinja2", "https://files.pythonhosted.org/packages/62/a1/3d680cbfd5f4b8f15abc1d571870c5fc3e594bb582bc3b64ea099db13e56/jinja2-3.1.6-py3-none-any.whl",
            "85ece4451f492d0c13c5dd7c13a64681a86afae63a5f347908daf103ce6d2f67", "jinja2-3.1.6-py3-none-any.whl", 134899),
        new("basalt-markupsafe", "Basalt · markupsafe", "https://files.pythonhosted.org/packages/3f/bf/62495e180b7000aaf30000fff849e933f74264638057176cf46852500adc/markupsafe-3.0.4-cp312-cp312-win_amd64.whl",
            "11935df9bf455ed0c04eb87bcd720f02b1fe5e02128a9430f23aed6f93336fc7", "markupsafe-3.0.4-cp312-cp312-win_amd64.whl", 14303),
        new("basalt-numpy", "Basalt · numpy", "https://files.pythonhosted.org/packages/d1/71/b1ce51834c21020d189332979d38ba7350eb6cd7ca8c8ec424a663b0ca6f/numpy-2.5.5-cp312-cp312-win_amd64.whl",
            "919eb420662b0b4ba34889df503f3d5329775b0c1d5f7e5f5af4fba8315b1e30", "numpy-2.5.5-cp312-cp312-win_amd64.whl", 12580189),
        new("basalt-pillow", "Basalt · pillow", "https://files.pythonhosted.org/packages/ff/cd/73a79ecdc822076002eb24b5e1e4a530b0bb5310fcb6d239abbec877110b/pillow-13.0.0-cp312-cp312-win_amd64.whl",
            "ff3fe9eb621fbb9db4c4be33ab946f6bac5f98ab50ca8d3260503653656c961b", "pillow-13.0.0-cp312-cp312-win_amd64.whl", 7272166),
        new("basalt-psutil", "Basalt · psutil", "https://files.pythonhosted.org/packages/b4/90/e2159492b5426be0c1fef7acba807a03511f97c5f86b3caeda6ad92351a7/psutil-7.2.2-cp37-abi3-win_amd64.whl",
            "eb7e81434c8d223ec4a219b5fc1c47d0417b12be7ea866e24fb5ad6e84b3d988", "psutil-7.2.2-cp37-abi3-win_amd64.whl", 137737),
        new("basalt-pypdf", "Basalt · pypdf", "https://files.pythonhosted.org/packages/22/9e/d1dfa9f3fe72390050fff365c34137aab93f9d46771046fdd33ba0281ada/pypdf-7.4.2-py3-none-any.whl",
            "50c057d2928b337757944aff50d9da4f72666381f9f94f3684f490f1380bd3f7", "pypdf-7.4.2-py3-none-any.whl", 441183),
        new("basalt-pyyaml", "Basalt · pyyaml", "https://files.pythonhosted.org/packages/53/e8/1f393fa258c0f26d284e8d511b928106754871d2b62a1bb3365aaf220540/pyyaml-6.0.5-cp312-cp312-win_amd64.whl",
            "f570b8a68c24563f835c398a63114daabc93edac6d96500018bf944ebe6b3e17", "pyyaml-6.0.5-cp312-cp312-win_amd64.whl", 154977),
        new("basalt-regex", "Basalt · regex", "https://files.pythonhosted.org/packages/e4/fb/deaa8af3fee0571ea48060cfc0fffd9a081576ddc1f6acb06395fe768d43/regex-2026.12.19-cp312-cp312-win_amd64.whl",
            "8c4933dc5f379102be00782062219e1a4529577facc34b232f621d7a1536813f", "regex-2026.12.19-cp312-cp312-win_amd64.whl", 285556),
        new("basalt-tqdm", "Basalt · tqdm", "https://files.pythonhosted.org/packages/62/3b/1be88874b4a3ba59026e1eb28bf3a1e9b56641162e86cbfd38baeb3282d9/tqdm-4.70.2-py3-none-any.whl",
            "5420da0446299e28e4ffacbf567e78f76c304202c830ce2d8333284137ec592e", "tqdm-4.70.2-py3-none-any.whl", 80326),
    ];

    public static string Root(AppPaths paths, bool recovery = false) => recovery
        ? Path.Combine(paths.Runtime, Recovery.Id, RecoveryDirectory)
        : Path.Combine(paths.Runtime, Engine.Id, DirectoryName);
    public static string Python(AppPaths paths, bool recovery = false) => Path.Combine(Root(paths, recovery), "python.exe");
    private static string Binary(AppPaths paths, bool recovery) => Path.Combine(Root(paths, recovery), "bin", "basalt.exe");
    private static string ExpertProfile(AppPaths paths) => Path.Combine(Root(paths), "data", "forja.prof");
    public static bool IsPrepared(AppPaths paths, bool recovery = false) =>
        File.Exists(Python(paths, recovery)) && File.Exists(Binary(paths, recovery))
        && File.Exists(Path.Combine(Root(paths, recovery), "serve", "server.py"))
        && (recovery || (File.Exists(ExpertProfile(paths)) && File.Exists(Path.Combine(Root(paths), "tools", "model_file.py"))))
        && InklingProfile.CudaLibraries.All(file => File.Exists(Path.Combine(paths.InklingCudaDirectory, file)));

    public const int Large = 196608, Maximum = 262144;
    public static bool Expanded(int context) => context is Large or Maximum;
    public static int ReserveFor(int context) => Expanded(context) ? 1536 : ReserveMiB;
    public static int[] Contexts(HardwareReport? hardware) =>
        hardware is { Has64GB: true, Problem: null, SelectedGpu.IsRtx3090: false }
            ? [.. QwenPlannerProfile.Contexts, Large, Maximum] : QwenPlannerProfile.Contexts;

    public static void Validate(int context)
    {
        if (!Expanded(context)) QwenPlannerProfile.Validate(context);
    }

    public const int LargeRamMiB = 36 * 1024;

    public static void CheckMemory(int context, HardwareReport hardware)
    {
        Validate(context);
        if (Expanded(context) && !Contexts(hardware).Contains(context))
            throw new InvalidOperationException("192K y 256K requieren RTX 50 y 64 GB de RAM instalados.");
        if (GpuProfiles.StartRamProblem(EngineMode.Basalt, context, hardware.AvailableRamMiB) is { } problem)
            throw new InvalidOperationException(problem);
    }

    public static string Configuration(string model, int gpu, int context, bool recovery = false, string? expertProfile = null)
    {
        Validate(context);
        var expanded = Expanded(context);
        var engine = new Dictionary<string, object>
        {
            ["vram-reserve-mib"] = ReserveFor(context),
            ["ple-io"] = expanded ? "ram" : "direct", ["drafter"] = "dflash2", ["spec"] = 8
        };
        if (recovery || expanded)
            engine["resident-budget-gib"] = expanded ? 16 : 8;
        else
        {
            engine["mmap-experts"] = true;
            engine["expert-profile"] = expertProfile ?? Path.Combine("data", "forja.prof");
            engine["adapt-swaps"] = 1;
            engine["adapt-decay"] = 0.97;
            engine["prefill"] = "auto:16384";
            engine["conversation-cache-page-lock"] = "off";
        }
        if (expanded) engine["kv-resident"] = QwenPlannerProfile.ExtendedContext;
        return JsonSerializer.Serialize(new
        {
            version = 2, engine,
            models = new[] { new Dictionary<string, object>
            {
                ["model"] = model, ["alias"] = QwenPlannerProfile.ModelId, ["gpu"] = gpu.ToString(CultureInfo.InvariantCulture),
                ["max-context"] = context, ["kv"] = "int8", ["reasoning-budget-tokens"] = 2048,
                ["vision"] = "dynamic"
            } }
        });
    }

    public static string[] Arguments(AppPaths paths, string model, int gpu, int context, int port, string key, bool recovery = false)
    {
        var config = Path.Combine(paths.Root, "basalt.json");
        AppPaths.AtomicWrite(config, Configuration(model, gpu, context, recovery, ExpertProfile(paths)));
        return ["-B", "-m", "serve.server", "--engine-bin", Binary(paths, recovery), "--health-loading", "503",
            "--config", config, "--host", "127.0.0.1", "--port", port.ToString(CultureInfo.InvariantCulture), "--api-key", key];
    }
}
