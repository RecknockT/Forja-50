using System.Globalization;

namespace MiIALocal.Core;

public sealed class GlimmerProfile(string artifacts, bool testDraftVision = false, bool testDirectTools = false, bool testPrepare = false, string? testPackDirectory = null, string? modelPath = null)
{
    public const int MinimumFreeMiB = 14600;
    internal const string ModelId = "muse-glimmer-1.5-30b";
    public const string Page = "https://huggingface.co/stort0/Muse-Glimmer-1.5-30B-Muse";
    public static readonly DownloadAsset Model = new("glimmer-15", "Glimmer 1.5 · Alto",
        Page + "/resolve/cda40e63b31461b6fa8498c3b227a8fd8bef56d5/Muse-Glimmer-1.5-30B.muse",
        "e0b81b8b2c1afbb273586f0991643aee34af4b06611a611734d6c5dd0f441c77", "Muse-Glimmer-1.5-30B.muse", 16738419272);
    public string Binary { get; } = Path.GetFullPath(Path.Combine(artifacts,
        (testDraftVision, testDirectTools) switch
        {
            (true, true) when testPrepare => "muse-prepare",
            (true, true) => "muse-direct-tools",
            (true, false) => "muse-verify-opt",
            (false, false) => "muse-optimized",
            _ => throw new ArgumentException("La prueba de herramientas requiere el ensayo de anillos.", nameof(testDirectTools))
        }, "muse.exe"));
    public string Pack { get; } = Path.GetFullPath(modelPath ?? Path.Combine(testPackDirectory ?? artifacts, Model.FileName));
    public static string BundledBinary => Path.Combine(AppContext.BaseDirectory, "muse-optimized", "muse.exe");
    public static GlimmerProfile Installed(AppPaths paths, AppSettings settings) =>
        new(AppContext.BaseDirectory, modelPath: paths.ActiveModelPath(settings));
    public bool Available => File.Exists(Binary) && File.Exists(Pack);

    internal string[] Arguments(int context, int port)
    {
        if (context is not (QwenPlannerProfile.Context or QwenPlannerProfile.ExtendedContext))
            throw new InvalidOperationException("El chat de Glimmer admite 96K y 128K.");
        return [Pack, "--serve", "--host", "127.0.0.1", "--port", port.ToString(CultureInfo.InvariantCulture),
            "--ctx", context.ToString(CultureInfo.InvariantCulture), "--spec", "15", "--reasoning-effort", "high",
            "--served-model-name", ModelId];
    }

    internal OwnedProcess Launch(AppPaths paths, GpuInfo gpu, int context, int port, string key, string log, long free)
    {
        if (!gpu.IsRtx50 || !gpu.HasRequiredMemory || string.IsNullOrWhiteSpace(gpu.Uuid))
            throw new InvalidOperationException("Glimmer requiere una RTX 50 de escritorio compatible.");
        if (free < MinimumFreeMiB) throw new InvalidOperationException("Liberá al menos 14.600 MiB de VRAM para abrir Glimmer.");
        return OwnedProcess.Start(Binary, Arguments(context, port), Path.GetDirectoryName(Binary)!, log,
            new Dictionary<string, string>
            {
                ["CUDA_VISIBLE_DEVICES"] = gpu.Uuid, ["FORJA_MUSE_KEY"] = key,
                ["PATH"] = paths.InklingCudaDirectory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH")
            });
    }
}
