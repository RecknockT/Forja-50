using System.Globalization;

namespace MiIALocal.Core;

/// <summary>Qwen4 on Ampere uses the RTX 30 KVMem distribution, including its own CUDA 12 runtime.</summary>
public static class PolyStrataProfile
{
    private const string Package = "kvmem-v0.20.poly2";
    private const string Archive = Package + "-windows-x64-nvidia-gtx10-16-rtx20-30-40-p100-v100-polystrata.zip";
    public static readonly DownloadAsset Engine = new("kvmem-poly-rtx30", "KVMem PolyStrata · RTX 3090",
        "https://github.com/kvmem/kvmem/releases/download/v0.20.poly2/" + Archive,
        "50523ab6b5c8f9181ae575efb0519f5129a99c4803d4155dbae51e7302f57e22", Archive, 832295311);

    public static bool Active(AppSettings settings) => GpuProfiles.Is3090(settings) && settings.EngineMode == EngineMode.Qwen4;
    public static string Root(AppPaths paths) => Path.Combine(paths.Runtime, Engine.Id, Package);
    public static string Python(AppPaths paths) => Path.Combine(Root(paths), "runtime", "python", "python.exe");
    private static string Worker(AppPaths paths) => Path.Combine(Root(paths), "workers", "polystrata", "strata-poly.exe");
    private static string Server(AppPaths paths) => Path.Combine(Root(paths), "tools", "polystrata", "server.py");
    private static string Source(AppPaths paths) => Path.Combine(Root(paths), "backends", "polystrata");
    public static bool IsPrepared(AppPaths paths) =>
        File.Exists(Python(paths)) && File.Exists(Worker(paths)) && File.Exists(Server(paths))
        && File.Exists(Path.Combine(Source(paths), "serve", "server.py"))
        && File.Exists(Path.Combine(Path.GetDirectoryName(Worker(paths))!, "cudart64_12.dll"));

    public static string[] Arguments(AppPaths paths, string model, GpuInfo gpu, int port, int context)
    {
        QwenPlannerProfile.Validate(context);
        if (!gpu.IsRtx3090 || !gpu.HasRequiredMemory || !gpu.Uuid.StartsWith("GPU-", StringComparison.Ordinal)
            || !Guid.TryParseExact(gpu.Uuid[4..], "D", out _))
            throw new InvalidDataException("No se pudo identificar la RTX 3090 para KVMem. Revisá el controlador NVIDIA.");
        return [
            "-B", Server(paths), "--source", Source(paths), "--worker", Worker(paths), "--model", model,
            "--gpu", gpu.Uuid, "--model-alias", QwenPlannerProfile.ModelId, "--host", "127.0.0.1",
            "--port", port.ToString(CultureInfo.InvariantCulture), "--context", context.ToString(CultureInfo.InvariantCulture),
            "--budget", "65536", "--reserve", "8192", "--prefill", "1024", "--max-tokens", "8192",
            "--thinking-budget", "2048", "--vram-reserve-mib", QwenPlannerProfile.PlaybackReserveMiB.ToString(CultureInfo.InvariantCulture),
            "--mtp-drafts", "3", "--kv-type", "q8_0"
        ];
    }
}
