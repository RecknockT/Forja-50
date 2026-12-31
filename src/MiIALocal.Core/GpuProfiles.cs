using System.Text.Json;

namespace MiIALocal.Core;

public sealed record GpuPreset(string Id, string DisplayName, int ContextTokens, bool BasicContextProbeValidated)
{
    // Independent factories allow adjusting each board after physical measurements.
    public EngineTuning CreateTuning(int? context = null) => Id switch
    {
        "rtx5080-desktop-16gb" => new(),
        "rtx5070ti-desktop-16gb" => new(),
        GpuProfiles.Rtx4080Id => new() { PrefillChunk = 512 },
        GpuProfiles.Rtx3090Id => new()
        {
            HistoryTokens = (context ?? ContextTokens) == 131072 ? 98304 : (context ?? ContextTokens) == 65536 ? 49152 : 24576,
            GenerationReserve = (context ?? ContextTokens) == 32768 ? 8192 : 16384,
            PrefillChunk = 512
        },
        _ => throw new InvalidDataException("Perfil de placa desconocido.")
    };
    public bool Matches(int context, EngineTuning tuning) => context == ContextTokens && JsonSerializer.Serialize(tuning) == JsonSerializer.Serialize(CreateTuning());
    public bool MatchesTuning(int context, EngineTuning tuning) => JsonSerializer.Serialize(tuning) == JsonSerializer.Serialize(CreateTuning(context));
}

public static class GpuProfiles
{
    public const string Rtx3090Id = "rtx3090-desktop-24gb";
    public const string Rtx4080Id = "rtx4080-desktop-16gb";
    public static bool Is4080(AppSettings settings) => settings.HardwareProfileId == Rtx4080Id;
    public static bool Is3090(AppSettings settings) => settings.HardwareProfileId == Rtx3090Id;
    public static int[] KvMemContexts(AppSettings settings) => Is3090(settings) ? [32768, 65536, 131072] : [32768, 65536];
    public static void ValidateBackend(AppSettings settings)
    {
        if (settings.EngineMode == EngineMode.NInfer5080)
            throw new InvalidDataException("El perfil de Qwen con NInfer fue retirado. Elegí Qwen4 o Inkling.");
        if (Is4080(settings) && settings.EngineMode == EngineMode.Basalt &&
            (settings.UseUncensored || settings.ContextTokens != QwenPlannerProfile.Context || settings.ReasoningLevel != QwenReasoning.High))
            throw new InvalidDataException("Basalt-RTX40 requiere Qwen4 en alto a 96K.");
        if (Is4080(settings) && settings.EngineMode is not (EngineMode.KvMem or EngineMode.Qwen4 or EngineMode.Basalt))
            throw new InvalidDataException("La RTX 4080 admite Basalt-RTX40, Swift con KVMem o Qwen4 con llama.cpp.");
        if (Is3090(settings) && settings.EngineMode is not (EngineMode.KvMem or EngineMode.Qwen4))
            throw new InvalidDataException("La RTX 3090 requiere KVMem para RTX 30.");
        if (settings.EngineMode == EngineMode.Inkling) InklingProfile.Validate(settings.ContextTokens);
        if (settings.EngineMode == EngineMode.Basalt) BasaltProfile.Validate(settings.ContextTokens);
        if (settings.EngineMode == EngineMode.Glimmer)
        {
            if (settings.HardwareProfileId is not ("rtx5080-desktop-16gb" or "rtx5070ti-desktop-16gb"))
                throw new InvalidDataException("Glimmer requiere una RTX 50 compatible.");
            QwenPlannerProfile.Validate(settings.ContextTokens);
        }
        if (settings.EngineMode == EngineMode.Qwen4) QwenPlannerProfile.Validate(settings.ContextTokens);
        if (settings.EngineMode == EngineMode.KvMem && !KvMemContexts(settings).Contains(settings.ContextTokens))
            throw new InvalidDataException("Ese contexto KVMem no está habilitado para esta placa. Restaurá el perfil recomendado.");
    }
    public static GpuPreset For(GpuInfo gpu)
    {
        if (!gpu.HasRequiredMemory) throw new InvalidDataException("El perfil requiere 16 GB de VRAM en RTX 4080 o RTX 50, o 24 GB en RTX 3090.");
        return gpu.Name switch
        {
            "NVIDIA GeForce RTX 5080" => new("rtx5080-desktop-16gb", "RTX 5080 · escritorio", 65536, true),
            "NVIDIA GeForce RTX 4080" => new(Rtx4080Id, "RTX 4080 · escritorio", 65536, false),
            "NVIDIA GeForce RTX 5070 Ti" => new("rtx5070ti-desktop-16gb", "RTX 5070 Ti · escritorio", 65536, false),
            "NVIDIA GeForce RTX 3090" => new(Rtx3090Id, "RTX 3090 · escritorio", 131072, false),
            _ => throw new InvalidDataException("Esta versión solo admite RTX 4080, 5070 Ti, 5080 y 3090 de escritorio.")
        };
    }
    public static GpuPreset Apply(AppSettings settings, GpuInfo gpu, bool bundledGlimmer = false)
    {
        var preset = For(gpu);
        var previousEngine = settings.EngineMode;
        if (settings.EngineMode == EngineMode.NInfer5080) MigrateNinfer(settings);
        var manualSwift = gpu.IsRtx3090 && settings.EngineMode == EngineMode.KvMem && !settings.UseRecommendedProfile;
        var engine = (settings.UseRecommendedEngine && !manualSwift) || (gpu.IsRtx3090 && settings.EngineMode is EngineMode.Inkling or EngineMode.Basalt)
            ? (gpu.IsRtx3090 ? EngineMode.Qwen4 : EngineMode.Basalt) : settings.EngineMode;
        if (gpu.IsRtx50 && bundledGlimmer && settings.UseRecommendedEngine && !settings.UseUncensored
            && !(settings.EngineMode == EngineMode.Basalt && BasaltProfile.Expanded(settings.ContextTokens)))
            engine = EngineMode.Glimmer;
        if (gpu.IsRtx3090 && settings.EngineMode == EngineMode.Glimmer) engine = EngineMode.Qwen4;
        if (gpu.IsRtx4080)
        {
            engine = !settings.UseRecommendedEngine && settings.EngineMode is (EngineMode.Qwen4 or EngineMode.KvMem)
                ? settings.EngineMode : EngineMode.Basalt;
            if (!Is4080(settings)) settings.LicenseAccepted = false;
            if (engine == EngineMode.KvMem && (!Is4080(settings) || settings.ContextTokens is not (32768 or 65536)))
                settings.UseRecommendedProfile = true;
        }
        if (gpu.IsRtx3090 && settings.HardwareProfileId != preset.Id && engine == EngineMode.Qwen4)
            settings.LicenseAccepted = false;
        if (settings.EngineMode != engine)
        {
            settings.EngineMode = engine;
            settings.UseUncensored = false;
            settings.LicenseAccepted = false;
            if (engine == EngineMode.Basalt) settings.ContextTokens = QwenPlannerProfile.ExtendedContext;
            if (engine == EngineMode.Glimmer && (previousEngine != EngineMode.Basalt || settings.AutomaticContext))
                settings.ContextTokens = QwenPlannerProfile.ExtendedContext;
            if (engine == EngineMode.Qwen4) settings.ContextTokens = QwenPlannerProfile.Context;
        }
        if (gpu.IsRtx4080 && engine == EngineMode.Basalt)
        {
            settings.UseUncensored = false;
            settings.ContextTokens = QwenPlannerProfile.Context;
            settings.ReasoningLevel = QwenReasoning.High;
        }
        if (settings.UseRecommendedProfile && settings.EngineMode == EngineMode.KvMem) { settings.ContextTokens = preset.ContextTokens; settings.Tuning = preset.CreateTuning(); }
        if (engine == EngineMode.Qwen4 && gpu.IsRtx3090 && (settings.HardwareProfileId != preset.Id || settings.EngineMode != previousEngine))
            settings.ContextTokens = QwenPlannerProfile.ExtendedContext;
        if (settings.EngineMode == EngineMode.Qwen4 && !QwenPlannerProfile.Contexts.Contains(settings.ContextTokens))
            settings.ContextTokens = QwenPlannerProfile.Context;
        settings.HardwareProfileId = preset.Id;
        return preset;
    }
    internal static void MigrateNinfer(AppSettings settings)
    {
        settings.EngineMode = EngineMode.Qwen4;
        settings.UseRecommendedEngine = true;
        settings.LicenseAccepted = false;
        settings.ContextTokens = QwenPlannerProfile.Context;
    }
    public static bool SupportsAutomaticContext(AppSettings settings) =>
        Is3090(settings) ? settings.EngineMode == EngineMode.Qwen4 : !Is4080(settings) && settings.EngineMode is (EngineMode.Basalt or EngineMode.Glimmer);

    // Free VRAM selects the context. StartRamProblem checks RAM separately.
    public static bool AdjustContext(AppSettings settings, HardwareReport hardware)
    {
        if (!settings.AutomaticContext || !SupportsAutomaticContext(settings) || hardware.Problem != null
            || hardware.SelectedGpu is not { } gpu || gpu.IsRtx3090 != Is3090(settings)
            || gpu.FreeMiB <= 0) return false;
        var minimum = gpu.IsRtx3090
            ? PolyStrataMinimumFreeMiB(QwenPlannerProfile.ExtendedContext)
            : BasaltProfile.Automatic128VramMiB;
        var next = gpu.FreeMiB >= minimum ? QwenPlannerProfile.ExtendedContext : QwenPlannerProfile.Context;
        if (settings.ContextTokens == next) return false;
        settings.ContextTokens = next;
        return true;
    }

    public const int MinimumStartRamMiB = 15000;
    public static int MinimumRamMiB(EngineMode engine, int context) =>
        engine == EngineMode.Glimmer ? BasaltProfile.MinimumRamMiB :
        engine != EngineMode.Basalt ? MinimumStartRamMiB
            : BasaltProfile.Expanded(context) ? BasaltProfile.LargeRamMiB : BasaltProfile.MinimumRamMiB;

    public static string? StartRamProblem(EngineMode engine, int context, long availableMiB)
    {
        var required = MinimumRamMiB(engine, context);
        return availableMiB < required
            ? $"Para iniciar se requieren {required:N0} MiB de RAM libres. Hay {availableMiB:N0} MiB disponibles."
            : null;
    }

    public static string? MemoryProblem(EngineMode engine, int context, HardwareReport hardware)
    {
        if (hardware.Problem is { } problem) return problem;
        var gpu = hardware.SelectedGpu!;
        var profile = new AppSettings { HardwareProfileId = For(gpu).Id, EngineMode = engine, ContextTokens = context };
        if (engine == EngineMode.Basalt && BasaltProfile.Expanded(context))
        {
            if (!BasaltProfile.Contexts(hardware).Contains(context)) return "Se requieren 64 GB de RAM y RTX 50.";
        }
        if (StartRamProblem(engine, context, hardware.AvailableRamMiB) is { } ramProblem) return ramProblem;
        var minimum = MinimumFreeMiB(profile, gpu);
        return gpu.FreeMiB < minimum ? $"Se requieren {minimum:N0} MiB de VRAM libres." : null;
    }

    private static int PolyStrataMinimumFreeMiB(int context) =>
        context == QwenPlannerProfile.ExtendedContext ? 20000 : 18500;
    public static int MinimumQwenMiB(AppSettings settings) => Is3090(settings)
        ? PolyStrataMinimumFreeMiB(settings.ContextTokens)
        : QwenPlannerProfile.MinimumFreeFor(settings.ContextTokens);
    public static int MinimumFreeMiB(AppSettings settings, GpuInfo gpu) => settings.EngineMode == EngineMode.Glimmer ? GlimmerProfile.MinimumFreeMiB
        : settings.EngineMode == EngineMode.Basalt ? BasaltProfile.MinimumFreeFor(settings.ContextTokens)
        : settings.EngineMode == EngineMode.Qwen4 ? MinimumQwenMiB(settings)
        : settings.EngineMode == EngineMode.Inkling ? InklingProfile.MinimumFreeFor(settings.ContextTokens) : settings.EngineMode == EngineMode.NInfer5080
        ? (settings.ContextTokens == 131072 ? 15500 : Ninfer5080Profile.For(gpu).MinimumFreeMiB)
        : gpu.IsRtx3090 && settings.ContextTokens == 131072 ? 20000 : gpu.IsRtx3090 && settings.ContextTokens == 65536 ? 17000 : 13000;
}
