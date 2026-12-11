using System.Globalization;

namespace MiIALocal.Core;

public static class QwenPlannerProfile
{
    public const int Context = 98304;
    // The 96K planning run with 18 CPU expert layers added about 13,300 MiB of VRAM.
    public const int MinimumFreeMiB = 14000;
    public const int RecommendedAvailableRamMiB = 24500;
    public const string ModelId = "qwen4-planner";
    public const string ModelName = "Qwen4-35B-A3B · UD-IQ4_XS";
    private const string ModelSource = "https://huggingface.co/unsloth/Qwen4-35B-A3B-GGUF/resolve/85a51187d937d87d799be9a10fa30732ee31432c/UD-IQ4_XS/";
    private const string ModelFile = "Qwen4-35B-A3B-UD-IQ4_XS-00001-of-00002.gguf";
    private const string EmbeddingsFile = "Qwen4-35B-A3B-UD-IQ4_XS-00002-of-00002.gguf";
    private const string EngineFile = "llama-b13002-bin-win-cuda-13.5-x64.zip";
    public static readonly DownloadAsset Model = new("qwen4-planner-model", ModelName, ModelSource + ModelFile,
        "513d029c8c267ee07c9d6742dd9958629bb73d4046604524ce3a6734b813120c", ModelFile, 20516282464);
    public static readonly DownloadAsset Embeddings = new("qwen4-planner-embeddings", "Qwen4 · embeddings", ModelSource + EmbeddingsFile,
        "419b93856e79a6f2338160d98d3b6b75042c57786af92c3010405b7b808dc4b4", EmbeddingsFile, 11520258240);
    public static readonly DownloadAsset Engine = new("llama-qwen4-planner", "llama.cpp b13002 · Qwen4",
        "https://github.com/ggml-org/llama.cpp/releases/download/b13002/" + EngineFile,
        "6832737cef4694f480438af4bca69c059f439680ef54f900db47fbe606c23b84", EngineFile, 234802822);

    public static string ModelPath(AppPaths paths, AppSettings settings, DownloadAsset asset) =>
        Path.Combine(paths.ModelDirectoryPath(settings), asset.FileName);
    public static string EnginePath(AppPaths paths) => Path.Combine(paths.Runtime, Engine.Id, "llama-server.exe");
    public static bool IsPrepared(AppPaths paths, AppSettings settings) => File.Exists(EnginePath(paths))
        && File.Exists(ModelPath(paths, settings, Model)) && File.Exists(ModelPath(paths, settings, Embeddings))
        && InklingProfile.CudaLibraries.All(file => File.Exists(Path.Combine(paths.InklingCudaDirectory, file)));

    public static string[] Arguments(string model, int gpuIndex, int port, string key) =>
    [
        "-m", model, "--alias", ModelId, "--host", "127.0.0.1", "--port", port.ToString(CultureInfo.InvariantCulture),
        "--api-key", key, "--device", $"CUDA{gpuIndex}", "-ngl", "99", "--fit", "off",
        "-ot", "per_layer_token_embd=CPU", "--n-cpu-moe", "18", "--load-mode", "mmap", "--lazy-mode", "on",
        "-c", Context.ToString(CultureInfo.InvariantCulture), "-np", "1", "-t", "8", "-tb", "8",
        "-b", "512", "-ub", "256", "-fa", "on", "-ctk", "q8_0", "-ctv", "q8_0",
        "--jinja", "--reasoning-budget", "2048"
    ];
}
