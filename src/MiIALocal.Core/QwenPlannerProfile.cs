using System.Globalization;

namespace MiIALocal.Core;

public static class QwenPlannerProfile
{
    public const int Context = 98304;
    public const int ExtendedContext = 131072;
    public static int[] Contexts => [Context, ExtendedContext];
    public static void Validate(int context)
    {
        if (!Contexts.Contains(context)) throw new InvalidDataException("Qwen4 admite 96K o 128K.");
    }
    public const int PlaybackReserveMiB = 512;
    // Rounded up from the RTX 5080 measurements with Q8/Q8 and 96K.
    public const int PreferredFreeMiB = 13300 + PlaybackReserveMiB;
    public const int MinimumFreeMiB = 12250 + PlaybackReserveMiB;
    public const int RecommendedAvailableRamMiB = 24500;
    public const string ModelId = "qwen4-planner";
    public const string ModelName = "Qwen4-35B-A3B · GSQ-RCO IQ3_XXS";
    private const string ModelSource = "https://huggingface.co/ISTA-DASLab/Qwen4-35B-A3B-GSQ-RCO-GGUF/resolve/5ad37d0645bfce69cab202c1077fad1243e25bed/";
    private const string ModelFile = "Qwen4-35B-A3B-GSQ-RCO-IQ3_XXS-00001-of-00002.gguf";
    private const string EmbeddingsFile = "Qwen4-35B-A3B-GSQ-RCO-IQ3_XXS-00002-of-00002.gguf";
    private const string EngineFile = "llama-b13435-bin-win-cuda-13.5-x64.zip";
    public static readonly DownloadAsset Model = new("qwen4-planner-model", ModelName, ModelSource + ModelFile,
        "6c9edd5ee7913f23bb57160408b0f9c7acf9d92354b84dcaba7bdbc0a0e5b033", ModelFile, 15537914144);
    public static readonly DownloadAsset Embeddings = new("qwen4-planner-embeddings", "Qwen4 · tabla Q8", ModelSource + "ngram/Qwen4-35B-A3B-ngram-Q8_0.gguf",
        "537fac733dd303202d4d13e517fd27eb0726b4e6452a45ae6540fa5db067ba0e", EmbeddingsFile, 21760487616);
    private const string PreviousSource = "https://huggingface.co/unsloth/Qwen4-35B-A3B-GGUF/resolve/85a51187d937d87d799be9a10fa30732ee31432c/UD-IQ4_XS/";
    internal static readonly DownloadAsset[] PreviousWeights =
    [
        new("qwen4-planner-iq4-model", "Qwen4 UD-IQ4_XS anterior", PreviousSource + "Qwen4-35B-A3B-UD-IQ4_XS-00001-of-00002.gguf",
            "513d029c8c267ee07c9d6742dd9958629bb73d4046604524ce3a6734b813120c", "Qwen4-35B-A3B-UD-IQ4_XS-00001-of-00002.gguf", 20516282464),
        new("qwen4-planner-iq4-embeddings", "Qwen4 UD-IQ4_XS anterior · tabla", PreviousSource + "Qwen4-35B-A3B-UD-IQ4_XS-00002-of-00002.gguf",
            "419b93856e79a6f2338160d98d3b6b75042c57786af92c3010405b7b808dc4b4", "Qwen4-35B-A3B-UD-IQ4_XS-00002-of-00002.gguf", 11520258240)
    ];
    public static readonly DownloadAsset Engine = new("llama-qwen4-b13435", "llama.cpp b13435 · Qwen4",
        "https://github.com/ggml-org/llama.cpp/releases/download/b13435/" + EngineFile,
        "87fbc108d57e6aad439463efa6d1753702eae45fecbca133616247e5b6737dde", EngineFile, 230106910);

    public static string ModelPath(AppPaths paths, AppSettings settings, DownloadAsset asset) =>
        Path.Combine(paths.ModelDirectoryPath(settings), asset.FileName);
    public static string EnginePath(AppPaths paths) => Path.Combine(paths.Runtime, Engine.Id, "llama-server.exe");
    public static bool IsPrepared(AppPaths paths, AppSettings settings)
    {
        if (!File.Exists(ModelPath(paths, settings, Model)) || !File.Exists(ModelPath(paths, settings, Embeddings))) return false;
        if (GpuProfiles.Is3090(settings)) return PolyStrataProfile.IsPrepared(paths);
        return File.Exists(EnginePath(paths))
            && InklingProfile.CudaLibraries.All(file => File.Exists(Path.Combine(paths.InklingCudaDirectory, file)));
    }

    private static int ExtraContextMiB(int context) => context == ExtendedContext ? 550 : 0;
    public static int MinimumFreeFor(int context) => MinimumFreeMiB + ExtraContextMiB(context);
    public static int CpuExpertLayers(long freeMiB, int context = Context) => context == Context && freeMiB >= PreferredFreeMiB + ExtraContextMiB(context) ? 10
        : freeMiB >= MinimumFreeFor(context) ? 14
        : throw new InvalidOperationException($"Qwen4 necesita {MinimumFreeFor(context):N0} MiB libres para iniciar y reservar {PlaybackReserveMiB} MiB para otras apps. Hay {freeMiB:N0} MiB libres.");

    public static string[] Arguments(string model, int gpuIndex, int port, string key, int cpuExpertLayers, int context = Context) =>
    [
        "-m", model, "--alias", ModelId, "--host", "127.0.0.1", "--port", port.ToString(CultureInfo.InvariantCulture),
        "--api-key", key, "--device", $"CUDA{gpuIndex}", "-ngl", "99", "--fit", "off",
        "-ot", "per_layer_token_embd=CPU", "--n-cpu-moe", cpuExpertLayers.ToString(CultureInfo.InvariantCulture), "--load-mode", "mmap", "--lazy-mode", "on",
        "-c", context.ToString(CultureInfo.InvariantCulture), "-np", "1", "-t", "8", "-tb", "8",
        "-b", "512", "-ub", "256", "-fa", "on", "-ctk", "q8_0", "-ctv", "q8_0",
        "--spec-type", "draft-mtp", "--spec-draft-n-max", "2", "--jinja", "--reasoning-budget", "2048"
    ];
}
