using System.Globalization;

namespace MiIALocal.Core;

public static class InklingProfile
{
    public const string ModelId = "inkling-local";
    public const string ModelName = "Inkling 2 Mini · GSQ-RCO IQ3_S";
    private static readonly bool Preview = Environment.GetEnvironmentVariable("FORJA_INKLING_B13638") == "1";
    public static readonly string RuntimeVersion = Preview ? "b13638" : "b13753";
    public const int Context = 65536;
    public const int ExperimentalContext = 98304;
    public const int MaxExperimentalContext = 131072;
    // The RTX 5080 test added up to 13,990 MiB with this 64K Q8/Q8 profile.
    public const int MinimumFreeMiB = 14250;
    // Provisional 96K threshold based on the smaller Q8/Q4 cache.
    public const int ExperimentalMinimumFreeMiB = 14750;
    public const int MaxExperimentalMinimumFreeMiB = 15150;
    public const int ThinkingTokens = 2048;
    public const int DraftTokens = 3;
    public const string KvType = "q8_0";
    public static string ValueCacheType(int context) => context == Context ? KvType : "q4_0";
    public const string ModelPage = "https://huggingface.co/ISTA-DASLab/Inkling-2-Mini-GSQ-RCO-GGUF";

    public static readonly DownloadAsset Model = new("inkling-model", ModelName,
        ModelPage + "/resolve/f0da1097633dd7c2f5733e4077cff861be122245/Inkling-2-Mini-GSQ-RCO-IQ3_S.gguf",
        "8a3515374c3cd9b65a1677b17e805bb1e32df8e98756e5f0d2fe1837d62aa4cb", "Inkling-2-Mini-GSQ-RCO-IQ3_S.gguf", 11425259648);
    public static readonly DownloadAsset Draft = new("inkling-draft", "Inkling DSpark Q8_0",
        "https://huggingface.co/unsloth/Inkling-2-Mini-GGUF/resolve/8078d149286eec7193795413b9e0643da6d11fa1/Mainline_Support/dspark-Inkling-2-Mini-Q8_0.gguf_file",
        "3da00cf7c31bbe5662b3c0d373ecf782d74d32ef43990acc158ce60c2add72e0", "dspark-Inkling-2-Mini-Q8_0.gguf", 503889952);
    private static readonly string RuntimeUrl = "https://github.com/ggml-org/llama.cpp/releases/download/" + RuntimeVersion + "/";
    private static readonly string EngineArchive = "llama-" + RuntimeVersion + "-bin-win-cuda-13.5-x64.zip";
    private const string CudaArchive = "cudart-llama-bin-win-cuda-13.5-x64.zip";
    public static readonly DownloadAsset Engine = Preview
        ? new("llama-inkling-b13638", "llama.cpp b13638 (preview)", RuntimeUrl + EngineArchive,
            "fd48ef33c75a1e04cd74f54668caff12edf4119885ee41a0ee20237bea649c64", EngineArchive, 241000617)
        : new("llama-inkling-b13753", "llama.cpp " + RuntimeVersion, RuntimeUrl + EngineArchive,
        "564f1c511ed94d4443b422e3132364a8a01cd5cd2c7a437f2a514778b93d1e65", EngineArchive, 230512208);
    public static readonly DownloadAsset Cuda = new("llama-inkling-cuda", "Bibliotecas CUDA 13.5", RuntimeUrl + CudaArchive,
        "c2bf4cc202bfbaaa7a0b75f5082457c3811326947bb216059b72839d844e9cba", CudaArchive, 426314199);
    public static readonly string[] CudaLibraries = ["cudart64_13.dll", "cublas64_13.dll", "cublasLt64_13.dll"];

    public static int[] Contexts => [Context, ExperimentalContext, MaxExperimentalContext];

    public static void Validate(int context)
    {
        if (context is not (Context or ExperimentalContext or MaxExperimentalContext))
            throw new InvalidDataException("Inkling admite 64K, 96K experimental o 128K experimental.");
    }

    public static int MinimumFreeFor(int context) =>
        context switch
        {
            Context => MinimumFreeMiB,
            ExperimentalContext => ExperimentalMinimumFreeMiB,
            MaxExperimentalContext => MaxExperimentalMinimumFreeMiB,
            _ => throw new InvalidDataException("Contexto de Inkling no admitido.")
        };

    public static string[] Arguments(string modelPath, string draftPath, int device, int port, string key, int context)
    {
        Validate(context);
        return
        [
            "-m", modelPath, "-md", draftPath, "--alias", ModelId,
            "--host", "127.0.0.1", "--port", port.ToString(CultureInfo.InvariantCulture), "--api-key", key,
            "--device", $"CUDA{device}", "--device-draft", $"CUDA{device}", "-ngl", "99", "-ngld", "99",
            "-c", context.ToString(CultureInfo.InvariantCulture), "-np", "1", "-fa", "on", "-ctk", KvType, "-ctv", ValueCacheType(context),
            "--jinja", "--reasoning-budget", ThinkingTokens.ToString(CultureInfo.InvariantCulture),
            "--spec-type", "draft-dspark", "--spec-draft-n-max", DraftTokens.ToString(CultureInfo.InvariantCulture)
        ];
    }
}
