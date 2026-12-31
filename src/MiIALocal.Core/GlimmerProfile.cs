using System.Globalization;

namespace MiIALocal.Core;

public sealed class GlimmerProfile(string artifacts, bool testDraftVision = false, bool testDirectTools = false, bool testPrepare = false, string? testPackDirectory = null)
{
    public const int MinimumFreeMiB = 14600;
    internal const string ModelId = "muse-glimmer-1.5-30b";
    public static readonly DownloadAsset Model = new("glimmer-local", "Glimmer 1.5 · Alto", "",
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
    public string Pack { get; } = Path.GetFullPath(Path.Combine(testPackDirectory ?? artifacts, Model.FileName));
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
        if (!gpu.IsSupported || gpu.IsRtx3090 || !gpu.HasRequiredMemory || string.IsNullOrWhiteSpace(gpu.Uuid))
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
