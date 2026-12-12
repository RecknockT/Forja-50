using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace MiIALocal.Core;

public enum RuntimeState { Stopped, Loading, Ready, Stopping, Error }
public sealed class RuntimeSupervisor(AppPaths paths, HttpClient client) : IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private OwnedProcess? model, agent;
    private string project = "";
    private string modelKey = "";
    private string loadedProfile = "";
    private string agentProfile = "";
    public string AgentPassword { get; private set; } = "";
    public int AgentPort { get; private set; }
    public int ModelPort { get; private set; }
    public RuntimeState State { get; private set; } = RuntimeState.Stopped;
    public event Action<RuntimeState, string>? StateChanged;
    private void SetState(RuntimeState state, string text) { State = state; StateChanged?.Invoke(state, text); }

    public Task<string> StartAsync(AppSettings settings, GpuInfo gpu, string selectedProject, CancellationToken ct) =>
        StartCoreAsync(settings, gpu, selectedProject, false, ct);

    public static bool LoadsOnDemand(EngineMode mode) => mode is EngineMode.Qwen4 or EngineMode.Inkling;

    public Task<string> OpenChatAsync(AppSettings settings, GpuInfo gpu, string selectedProject, CancellationToken ct) =>
        StartCoreAsync(settings, gpu, selectedProject, true, ct);
    private async Task<string> StartCoreAsync(AppSettings settings, GpuInfo gpu, string selectedProject, bool deferModel, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        var reuseAgent = false;
        try
        {
            var preset = GpuProfiles.For(gpu);
            if (settings.HardwareProfileId != preset.Id) throw new InvalidOperationException("La placa cambió. Volvé a comprobar el equipo y preparar su motor antes de iniciar.");
            GpuProfiles.ValidateBackend(settings);
            var qwen4 = settings.EngineMode == EngineMode.Qwen4;
            var inkling = settings.EngineMode == EngineMode.Inkling;
            if (!inkling && !qwen4) { _ = ContextProfile.For(settings.ContextTokens); settings.Tuning.Validate(settings.ContextTokens); }
            var engineExe = qwen4 ? QwenPlannerProfile.EnginePath(paths) : inkling ? paths.InklingEngineExe : paths.KvMemEngineExe(settings);
            var draftPath = inkling ? paths.InklingDraftPath(settings) : "";
            var modelAsset = ReleaseProfile.ModelFor(settings.EngineMode);
            var modelPath = paths.ActiveModelPath(settings);
            var context = settings.ContextTokens;
            var profileKey = string.Join(':', settings.EngineMode, settings.ContextTokens, gpu.Index, modelPath, engineExe,
                inkling ? draftPath : qwen4 ? "" : System.Text.Json.JsonSerializer.Serialize(settings.Tuning));
            selectedProject = Path.GetFullPath(selectedProject);
            if (!Directory.Exists(selectedProject)) throw new DirectoryNotFoundException("Elegí una carpeta de proyecto válida.");
            reuseAgent = State == RuntimeState.Ready && agentProfile == profileKey && project == selectedProject && agent is { HasExited: false };
            if (reuseAgent && (deferModel || ModelReady)) return AgentConfiguration.ProjectUrl(AgentPort, project);
            if (!new Provisioner(paths, new VerifiedDownloader(client)).IsPrepared(settings)) throw new InvalidOperationException("Primero prepará la IA o importá tu modelo descargado.");
            SetState(RuntimeState.Loading, deferModel ? "Abriendo OpenCode..." : $"Cargando {(qwen4 ? "Qwen4" : inkling ? "Inkling" : "Qwen")} en tu placa...");
            if (!reuseAgent && agent is not null) { await agent.DisposeAsync(); agent = null; }
            if (model is not null && loadedProfile != profileKey) { await model.DisposeAsync(); model = null; }
            if (!reuseAgent && !ModelReady)
            {
                ModelPort = FreePort();
                modelKey = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            }
            if (!deferModel && !ModelReady)
            {
                if (model is not null) { await model.DisposeAsync(); model = null; }
                if (!await VerifiedDownloader.MatchesAsync(modelPath, modelAsset, ct)) throw new InvalidDataException("El modelo no coincide con esta versión. Usá Preparar IA para repararlo.");
                if (qwen4 && !await VerifiedDownloader.MatchesAsync(QwenPlannerProfile.ModelPath(paths, settings, QwenPlannerProfile.Embeddings), QwenPlannerProfile.Embeddings, ct))
                    throw new InvalidDataException("Los embeddings de Qwen4 no coinciden con esta versión.");
                if (inkling && !await VerifiedDownloader.MatchesAsync(draftPath, InklingProfile.Draft, ct))
                    throw new InvalidDataException("El borrador DSpark no coincide con esta versión. Usá Preparar IA para repararlo.");
                if (!File.Exists(engineExe)) throw new InvalidOperationException("Falta el motor de esta versión. Usá Preparar IA para repararlo.");
                var cpuExperts = qwen4
                    ? QwenPlannerProfile.CpuExpertLayers((await HardwareDetector.ReadMemoryAsync(gpu.Index, ct)).FreeMiB, context)
                    : 0;
                var modelLog = NewLog("modelo");
                model = settings.EngineMode switch
                {
                    EngineMode.Qwen4 or EngineMode.Inkling => OwnedProcess.Start(engineExe, qwen4
                        ? QwenPlannerProfile.Arguments(modelPath, gpu.Index, ModelPort, modelKey, cpuExperts, context)
                        : InklingProfile.Arguments(modelPath, draftPath, gpu.Index, ModelPort, modelKey, context),
                        Path.GetDirectoryName(engineExe)!, modelLog, new Dictionary<string, string>
                        {
                            ["PATH"] = paths.InklingCudaDirectory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH")
                        }),
                    _ => StartKvMem(paths, settings, EngineArguments(modelPath, gpu.Index, ModelPort, modelKey, settings.ContextTokens, settings.Tuning), modelLog)
                };
                await model.WaitForReadyAsync(client, new($"http://127.0.0.1:{ModelPort}/health"), "Bearer " + modelKey, TimeSpan.FromMinutes(4), ct);
                if ((inkling || qwen4) && (await HardwareDetector.ReadMemoryAsync(gpu.Index, ct)).FreeMiB < QwenPlannerProfile.PlaybackReserveMiB)
                    throw new InvalidOperationException($"La IA se detuvo para dejar {QwenPlannerProfile.PlaybackReserveMiB} MiB de VRAM para otras apps. Liberá memoria y reintentá.");
                loadedProfile = profileKey;
            }
            ct.ThrowIfCancellationRequested();
            if (reuseAgent)
            {
                SetState(RuntimeState.Ready, $"{(qwen4 ? "Qwen4" : "Inkling")} listo. Podés continuar en el mismo chat.");
                return AgentConfiguration.ProjectUrl(AgentPort, project);
            }
            AgentPort = FreePort(); AgentPassword = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            var instruction = Path.Combine(paths.Root, "instrucciones.md");
            AppPaths.AtomicWrite(instruction, AgentConfiguration.Instructions);
            var agentTuning = inkling || qwen4 ? new EngineTuning() : settings.Tuning;
            var agentModelName = qwen4 ? QwenPlannerProfile.ModelName : inkling ? InklingProfile.ModelName : "Qwen 27B · Forja 50";
            var agentModelId = qwen4 ? QwenPlannerProfile.ModelId : inkling ? InklingProfile.ModelId : "qwen-local";

            var environment = new Dictionary<string, string>
            {
                ["XDG_DATA_HOME"] = Path.Combine(paths.Root, "agent-data"), ["XDG_STATE_HOME"] = Path.Combine(paths.Root, "agent-state"),
                ["XDG_CACHE_HOME"] = Path.Combine(paths.Root, "agent-cache"), ["XDG_CONFIG_HOME"] = Path.Combine(paths.Root, "agent-config"),
                ["OPENCODE_CONFIG_CONTENT"] = AgentConfiguration.Build(ModelPort, modelKey, instruction, context, agentTuning,
                    agentModelName, agentModelId, defaultPlan: qwen4),
                ["OPENCODE_SERVER_PASSWORD"] = AgentPassword, ["OPENCODE_SERVER_USERNAME"] = "opencode",
                ["OPENCODE_DISABLE_AUTOUPDATE"] = "true", ["OPENCODE_DISABLE_LSP_DOWNLOAD"] = "true", ["OPENCODE_DISABLE_DEFAULT_PLUGINS"] = "true",
                ["OPENCODE_DISABLE_SHARE"] = "true", ["DO_NOT_TRACK"] = "1", ["OTEL_SDK_DISABLED"] = "true",
                ["PATH"] = Path.GetDirectoryName(paths.GitExe) + ";" + Path.GetDirectoryName(paths.NodeExe) + ";" + Environment.GetEnvironmentVariable("PATH")
            };
            foreach (var (key, value) in GitHubConnection.GitEnvironment(paths)) environment[key] = value;
            agent = OwnedProcess.Start(paths.AgentExe, ["serve", "--hostname", "127.0.0.1", "--port", AgentPort.ToString(), "--pure"], selectedProject, NewLog("agente"), environment);
            var auth = "Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("opencode:" + AgentPassword));
            await agent.WaitForReadyAsync(client, new($"http://127.0.0.1:{AgentPort}/global/health"), auth, TimeSpan.FromMinutes(1), ct);
            project = selectedProject;
            agentProfile = profileKey;
            settings.LastProject = project; paths.SaveSettings(settings);
            SetState(RuntimeState.Ready, deferModel ? $"OpenCode listo. Al enviar un pedido se carga {agentModelName}." : "IA lista. Podés trabajar con los archivos y Git de tu proyecto.");
            return AgentConfiguration.ProjectUrl(AgentPort, project);
        }
        catch (Exception ex)
        {
            if (reuseAgent)
            {
                await StopModelCoreAsync();
                SetState(RuntimeState.Ready, ex is OperationCanceledException ? "Carga cancelada. OpenCode sigue abierto." : ex.Message);
            }
            else
            {
                await StopOwnedAsync();
                SetState(ex is OperationCanceledException ? RuntimeState.Stopped : RuntimeState.Error, ex is OperationCanceledException ? "Inicio cancelado." : ex.Message);
            }
            throw;
        }
        finally { gate.Release(); }
    }

    public async Task StopModelAsync()
    {
        await gate.WaitAsync();
        try { await StopModelCoreAsync(); }
        finally { gate.Release(); }
    }

    private async Task StopModelCoreAsync()
    {
        var previous = model;
        model = null;
        loadedProfile = "";
        if (previous is not null) await previous.DisposeAsync();
    }

    public async Task StopAsync()
    {
        await gate.WaitAsync();
        try { SetState(RuntimeState.Stopping, "Deteniendo la IA y liberando la GPU..."); await StopOwnedAsync(); SetState(RuntimeState.Stopped, "IA detenida. Tus chats y archivos siguen guardados."); }
        finally { gate.Release(); }
    }
    private async Task StopOwnedAsync()
    {
        var previousAgent = agent; agent = null;
        var previousModel = model; model = null;
        try { if (previousAgent is not null) await previousAgent.DisposeAsync(); }
        finally { if (previousModel is not null) await previousModel.DisposeAsync(); }
        AgentPassword = "";
    }
    public bool ModelReady => model is { HasExited: false };
    public bool ProcessesHealthy => State == RuntimeState.Ready && (model is null || ModelReady) && agent is { HasExited: false };
    public static int FreePort() { using var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); return ((IPEndPoint)listener.LocalEndpoint).Port; }
    private string NewLog(string name) => Path.Combine(paths.Logs, name + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
    public static OwnedProcess StartKvMem(AppPaths paths, AppSettings settings, IEnumerable<string> arguments, string logBase)
    {
        var executable = paths.KvMemEngineExe(settings);
        var environment = new Dictionary<string, string>
        {
            ["PATH"] = paths.KvMemCudaDirectory(settings) + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH")
        };
        return OwnedProcess.Start(executable, arguments, Path.GetDirectoryName(executable)!, logBase, environment);
    }
    public static string[] EngineArguments(string modelPath, int device, int port, string key, int contextTokens = ReleaseProfile.Context, EngineTuning? tuning = null)
    {
        tuning ??= new(); tuning.Validate(contextTokens);
        string N(object value) => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)!;
        string[] arguments = [modelPath, "--host", "127.0.0.1", "--port", N(port), "--api-key", key, "--device", N(device), "--model-id", "qwen-local", "--max-context", N(contextTokens), "--max-concurrency", "1", "--kvmem-budget", N(tuning.HistoryTokens), "--kvmem-gen-reserve", N(tuning.GenerationReserve), "--kvmem-host-mib", N(tuning.EffectiveHostMiB(contextTokens)), "--kvmem-sessions", "1", "--kvmem-sink-tokens", N(tuning.SinkTokens), "--kvmem-recent-tokens", N(tuning.RecentTokens), "--kv-dtype", tuning.KvType, "--gdn-state-fp16", "--prefill-chunk", N(tuning.PrefillChunk), "--spec", "mtp", "--draft-tokens", N(tuning.DraftTokens), "--ngram-draft-tokens", N(tuning.NgramDraftTokens), "--ngram-min-match", N(tuning.NgramMinMatch), "--device-profile", "off", "--default-thinking-budget", N(Math.Max(1, tuning.ThinkingTokens)), "--default-max-tokens", N(tuning.MaxOutput), "--temperature", N(tuning.Temperature), "--top-p", N(tuning.TopP), "--top-k", N(tuning.TopK), "--min-p", N(tuning.MinP)];
        return tuning.ThinkingTokens == 0 ? [.. arguments, "--no-thinking"] : arguments;
    }
    public static string[] Ninfer5080Arguments(string modelPath, int port, string apiKey, int contextTokens = Ninfer5080Profile.DefaultContext, bool vision = false, int device = 0, int automaticPrefill = Ninfer5080Profile.PrefillChunk, NativeEngineTuning? tuning = null)
    {
        tuning ??= new(); tuning.Validate(contextTokens);
        string N(object value) => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)!;
        var arguments = new List<string>
        {
            modelPath, "--host", "127.0.0.1", "--port", N(port), "--api-key", apiKey, "--device", N(device), "--model-id", Ninfer5080Profile.ModelId,
            "--max-context", N(contextTokens), "--kv-capacity", N(contextTokens), "--kv-dtype", Ninfer5080Profile.KvDtype,
            "--spec", "mtp", "--draft-tokens", N(tuning.DraftTokens), "--prefill-chunk", N(tuning.EffectivePrefill(automaticPrefill)),
            "--embedding-host", "--default-thinking-budget", N(Math.Max(1,tuning.ThinkingTokens)), "--default-max-tokens", N(tuning.MaxOutput),
            "--prefix-checkpoint-policy", Ninfer5080Profile.CheckpointPolicy, "--max-concurrency", "1",
            "--max-pending-requests", N(Ninfer5080Profile.MaxPendingRequests), "--pending-timeout-ms", N(Ninfer5080Profile.PendingTimeoutMs)
        };
        if (vision) arguments.AddRange(["--vision", "--vision-max-tokens", N(tuning.VisionMaxTokens)]);
        if (!tuning.CudaGraph) arguments.Add("--no-cuda-graph");
        if (tuning.ThinkingTokens == 0) arguments.Add("--no-thinking");
        return [.. arguments];
    }
    public async ValueTask DisposeAsync() { await StopAsync(); gate.Dispose(); }
}
