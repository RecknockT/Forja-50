using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace MiIALocal.Core;

public enum RuntimeState { Stopped, Loading, Ready, Stopping, Error }
public sealed record ModelLoadProgress(int Step, string Title, string Detail, double? Percent = null);
public sealed partial class RuntimeSupervisor(AppPaths paths, HttpClient client) : IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private OwnedProcess? model, agent;
    public ChatHistory? History { get; private set; }
    private GromiBridge? bridge;
    private string activeModel = "";
    public bool SharingWithGromi => bridge is not null;

    public async Task ShareWithGromiAsync(bool enabled)
    {
        await gate.WaitAsync();
        try
        {
            if (!enabled) await CloseBridgeAsync();
            else if (State == RuntimeState.Ready && ProcessesHealthy)
                bridge ??= new GromiBridge(ModelPort, modelKey, activeModel);
        }
        finally { gate.Release(); }
    }

    private async Task CloseBridgeAsync()
    {
        var previous = bridge;
        bridge = null;
        if (previous is not null) await previous.DisposeAsync();
    }

    private string modelKey = "";
    private string loadedProfile = "";
    private string agentProfile = "";
    public string AgentPassword { get; private set; } = "";
    public int AgentPort { get; private set; }
    public int ModelPort { get; private set; }
    public GpuMemorySample? BeforeLoad { get; private set; }
    public RuntimeState State { get; private set; } = RuntimeState.Stopped;
    public event Action<RuntimeState, string>? StateChanged;
    private volatile ModelLoadProgress? loadProgress;
    public ModelLoadProgress? LoadProgress => State == RuntimeState.Loading ? loadProgress : null;
    public Task<double?> ReadLoadPercentAsync(CancellationToken ct) =>
        LoadProgress?.Step == 2 && model != null && loadingBasalt
            ? BasaltProfile.ReadLoadPercentAsync(client, ModelPort, modelKey, ct)
            : Task.FromResult<double?>(null);
    private bool loadingBasalt;
    public BasaltCandidate? Candidate { get; set; }
    public GlimmerProfile? Glimmer { get; set; }
    private OwnedProcess? preparedVision;
    public async Task PrepareGlimmerVisionAsync(CancellationToken ct)
    {
        if (Glimmer is null || !ProcessesHealthy || activeModel != GlimmerProfile.ModelId ||
            model is not { } current || preparedVision == current || ct.IsCancellationRequested) return;
        try
        {
            // La torre ocupa unos 1,6 GiB de RAM fijada. El envío normal sigue disponible.
            if (HardwareDetector.RamSample().Free < 4096) return;
            preparedVision = current;
            using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{ModelPort}/vision/prepare");
            request.Headers.Authorization = new("Bearer", modelKey);
            using var response = await client.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            if (preparedVision == current) preparedVision = null;
        }
    }
    private void SetState(RuntimeState state, string text) { State = state; StateChanged?.Invoke(state, text); }

    public bool Browsing => State == RuntimeState.Stopped && History != null && !ModelReady;

    public async Task<string> BrowseAsync(string project, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (!ReleaseProfile.AgentV2 || ModelReady || State is not (RuntimeState.Stopped or RuntimeState.Error))
                throw new InvalidOperationException("El historial requiere el chat de Forja con la IA detenida.");
            if (Browsing && agent is { HasExited: false }) return await History!.BrowseAsync(project, ct);
            await StopOwnedAsync();
            try
            {
                var folder = Path.Combine(paths.Root, "workspace");
                Directory.CreateDirectory(folder);
                AgentPort = FreePort();
                AgentPassword = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
                var env = new Dictionary<string, string>
                {
                    ["OPENCODE_PASSWORD"] = AgentPassword,
                    ["OPENCODE_DISABLE_AUTOUPDATE"] = "true", ["OPENCODE_DISABLE_LSP_DOWNLOAD"] = "true",
                    ["OPENCODE_DISABLE_DEFAULT_PLUGINS"] = "true", ["OPENCODE_DISABLE_SHARE"] = "true",
                    ["DO_NOT_TRACK"] = "1", ["OTEL_SDK_DISABLED"] = "true",
                    ["OPENCODE_CONFIG_CONTENT"] = """
                        {"update":"disable","share":"disabled","permissions":[{"action":"*","resource":"*","effect":"deny"}],
                         "policies":[{"action":"provider.use","resource":"*","effect":"deny"}]}
                        """
                };
                foreach (var kind in new[] { "data", "state", "config", "cache" })
                    env["XDG_" + kind.ToUpperInvariant() + "_HOME"] = Path.Combine(paths.Root, "agent-" + kind, "v2");
                await StartAgentAsync(folder, env, true, ct);
                var url = await History!.BrowseAsync(project, ct);
                State = RuntimeState.Stopped;
                return url;
            }
            catch { await StopOwnedAsync(); throw; }
        }
        finally { gate.Release(); }
    }

    public async Task<string> StartAsync(AppSettings settings, GpuInfo gpu, string selectedProject, CancellationToken ct, PermissionMode? permissions = null, string? selectedChat = null)
    {
        await gate.WaitAsync(ct);
        try
        {
            var preset = GpuProfiles.For(gpu);
            if (settings.HardwareProfileId != preset.Id) throw new InvalidOperationException("La placa cambió. Volvé a comprobar el equipo y preparar su motor antes de iniciar.");
            GpuProfiles.ValidateBackend(settings);
            var installedGlimmer = settings.EngineMode == EngineMode.Glimmer;
            var basalt = settings.EngineMode == EngineMode.Basalt || installedGlimmer;
            if (installedGlimmer) Glimmer = GlimmerProfile.Installed(paths, settings);
            var glimmer = Glimmer;
            if (glimmer != null && (!(installedGlimmer ? gpu.IsRtx50 : BasaltCandidate.Supports(settings, gpu)) || !glimmer.Available))
                throw new InvalidOperationException("Revisá Glimmer local y el contexto de 96K o 128K antes de iniciar.");
            var candidate = glimmer == null && BasaltCandidate.Supports(settings, gpu) ? Candidate : null;
            var qwen4 = basalt || settings.EngineMode == EngineMode.Qwen4;
            var inkling = settings.EngineMode == EngineMode.Inkling;
            if (!inkling && !qwen4) { _ = ContextProfile.For(settings.ContextTokens); settings.Tuning.Validate(settings.ContextTokens); }
            var poly = PolyStrataProfile.Active(settings);
            var engineExe = settings.EngineMode switch
            {
                EngineMode.Basalt or EngineMode.Glimmer => glimmer?.Binary ?? BasaltProfile.Python(paths, gpu.IsRtx4080),
                EngineMode.Qwen4 when poly => PolyStrataProfile.Python(paths),
                EngineMode.Qwen4 => QwenPlannerProfile.EnginePath(paths),
                EngineMode.Inkling => paths.InklingEngineExe,
                _ => paths.KvMemEngineExe(settings)
            };
            var draftPath = inkling ? paths.InklingDraftPath(settings) : "";
            var modelAsset = glimmer == null ? ReleaseProfile.ModelFor(settings) : GlimmerProfile.Model;
            var modelPath = glimmer?.Pack ?? paths.ActiveModelPath(settings);
            var context = settings.ContextTokens;
            var profileKey = string.Join(':', settings.EngineMode, settings.ContextTokens, gpu.Index, modelPath, engineExe, candidate?.Binary,
                inkling ? draftPath : qwen4 ? "" : System.Text.Json.JsonSerializer.Serialize(settings.Tuning));
            var mode = permissions ?? settings.Permissions;
            var agentKey = profileKey + ":" + mode + ":" + settings.VerifyChanges;
            selectedProject = Directory.Exists(selectedProject) ? Path.GetFullPath(selectedProject) : "";
            if (ProcessesHealthy && agentProfile == agentKey)
                return selectedChat == null ? await History!.ResumeAsync(selectedProject, ct) : await History!.SelectedAsync(selectedProject, selectedChat, ct);
            await CloseBridgeAsync();
            var workingDirectory = selectedProject;
            if (workingDirectory.Length == 0)
            {
                workingDirectory = Path.Combine(paths.Root, "workspace");
                Directory.CreateDirectory(workingDirectory);
            }
            if (!new Provisioner(paths, new VerifiedDownloader(client)).IsPrepared(settings)) throw new InvalidOperationException("Primero prepará la IA o importá tu modelo descargado.");
            var shortName = glimmer != null ? "Glimmer 1.5" : candidate != null ? "Qwen4 · Basalt 0.12" : qwen4 ? "Qwen4" : inkling ? "Inkling" : "Qwen";
            loadProgress = new(1, $"Verificando {shortName}", "Comprobando los archivos locales del modelo.");
            SetState(RuntimeState.Loading, loadProgress.Title);
            if (agent is not null) { await agent.DisposeAsync(); agent = null; }
            if (model is not null && loadedProfile != profileKey) { await model.DisposeAsync(); model = null; }
            if (!ModelReady)
            {
                if (basalt && BasaltProfile.Expanded(context))
                    BasaltProfile.CheckMemory(context, await HardwareDetector.DetectAsync(ct));
                ModelPort = FreePort();
                modelKey = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
                if (model is not null) { await model.DisposeAsync(); model = null; }
                if (!await ModelIntegrity.VerifyAsync(paths, modelPath, modelAsset, ct, progress: (done, total) =>
                    loadProgress = new(1, $"Verificando {shortName}", $"{done / 1073741824d:N1} de {total / 1073741824d:N1} GiB leídos del disco",
                        total > 0 ? 100d * done / total : null)))
                    throw new InvalidDataException(glimmer != null
                        ? "El paquete local de Glimmer no coincide con la versión verificada."
                        : "El modelo no coincide con esta versión. Usá Preparar IA para repararlo.");
                if (qwen4 && !basalt && !await ModelIntegrity.VerifyAsync(paths, QwenPlannerProfile.ModelPath(paths, settings, QwenPlannerProfile.Embeddings), QwenPlannerProfile.Embeddings, ct))
                    throw new InvalidDataException("Los embeddings de Qwen4 no coinciden con esta versión.");
                if (inkling && !await ModelIntegrity.VerifyAsync(paths, draftPath, InklingProfile.Draft, ct))
                    throw new InvalidDataException("El borrador DSpark no coincide con esta versión. Usá Preparar IA para repararlo.");
                if (!File.Exists(engineExe)) throw new InvalidOperationException("Falta el motor de esta versión. Usá Preparar IA para repararlo.");
                if (GpuProfiles.StartRamProblem(settings.EngineMode, context, HardwareDetector.RamSample().Free) is { } ramProblem)
                    throw new InvalidOperationException(ramProblem);
                var needsCpuEstimate = qwen4 && !basalt && !poly;
                BeforeLoad = null;
                try { BeforeLoad = await HardwareDetector.ReadMemoryAsync(gpu.Index, ct); }
                catch (Exception ex) when (!needsCpuEstimate && !ct.IsCancellationRequested &&
                    ex is IOException or InvalidDataException or OperationCanceledException) { }
                var cpuExperts = needsCpuEstimate
                    ? QwenPlannerProfile.CpuExpertLayers(BeforeLoad!.FreeMiB, context)
                    : 0;
                var modelLog = NewLog("modelo");
                loadingBasalt = basalt && glimmer == null;
                loadProgress = new(2, $"Cargando {shortName} en la GPU", $"{gpu.Name} · Contexto de {context / 1024}K");
                SetState(RuntimeState.Loading, loadProgress.Title);
                model = settings.EngineMode switch
                {
                    EngineMode.Basalt or EngineMode.Glimmer when glimmer != null => glimmer.Launch(paths, gpu, context, ModelPort, modelKey,
                        modelLog, BeforeLoad?.FreeMiB ?? gpu.FreeMiB),
                    EngineMode.Basalt => LaunchBasalt(paths, modelPath, gpu.Index, context, ModelPort, modelKey, modelLog,
                        BeforeLoad?.FreeMiB ?? gpu.FreeMiB, settings.ReasoningLevel, candidate, gpu.IsRtx4080),
                    EngineMode.Qwen4 when poly => OwnedProcess.Start(engineExe,
                        PolyStrataProfile.Arguments(paths, modelPath, gpu, ModelPort, context),
                        PolyStrataProfile.Root(paths), modelLog, new Dictionary<string, string>
                        {
                            ["STRATA_API_KEY"] = modelKey, ["CUDA_DEVICE_ORDER"] = "PCI_BUS_ID",
                            ["STRATA_POLY_MIRROR"] = "0", ["PYTHONUTF8"] = "1"
                        }),
                    EngineMode.Qwen4 or EngineMode.Inkling => OwnedProcess.Start(engineExe, qwen4
                        ? QwenPlannerProfile.Arguments(modelPath, gpu.Index, ModelPort, modelKey, cpuExperts, context)
                        : InklingProfile.Arguments(modelPath, draftPath, gpu.Index, ModelPort, modelKey, context),
                        Path.GetDirectoryName(engineExe)!, modelLog, new Dictionary<string, string>
                        {
                            ["PATH"] = paths.InklingCudaDirectory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH")
                        }),
                    _ => StartKvMem(paths, settings, EngineArguments(modelPath, gpu.Index, ModelPort, modelKey, settings.ContextTokens, settings.Tuning), modelLog)
                };
                if (loadingBasalt) await BasaltProfile.WaitForModelAsync(model, client, ModelPort, modelKey, ct);
                else await model.WaitForReadyAsync(client, new($"http://127.0.0.1:{ModelPort}/health"), "Bearer " + modelKey, TimeSpan.FromMinutes(4), ct);
                const int minimum = QwenPlannerProfile.PlaybackReserveMiB;
                if ((inkling || qwen4) && !BasaltAda.Active(settings) &&
                    (await HardwareDetector.ReadMemoryAsync(gpu.Index, ct)).FreeMiB < minimum)
                    throw new InvalidOperationException($"La IA se detuvo para dejar {minimum} MiB de VRAM para otras apps. Liberá memoria y reintentá.");
                loadedProfile = profileKey;
            }
            ct.ThrowIfCancellationRequested();
            loadingBasalt = false;
            loadProgress = new(3, "Conectando el chat", $"{shortName} ya está cargado. Preparando las herramientas locales.");
            SetState(RuntimeState.Loading, loadProgress.Title);
            AgentPort = FreePort(); AgentPassword = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            var instruction = Path.Combine(paths.Root, "instrucciones.md");
            var gitEnvironment = GitHubConnection.GitEnvironment(paths);
            AppPaths.AtomicWrite(instruction, AgentConfiguration.ComposeInstructions(gitEnvironment.Count != 0, settings.CustomInstructions, settings.VerifyChanges && ReleaseProfile.AgentV2));
            var agentTuning = glimmer != null ? new EngineTuning { AgentTemperature = 0, MaxOutput = 16384 } : inkling || qwen4 ? new EngineTuning() : settings.Tuning;
            var agentModelName = basalt ? modelAsset.Name : qwen4 ? QwenPlannerProfile.ModelName : inkling ? InklingProfile.ModelName : "Qwen 27B · Forja 50";
            var agentModelId = glimmer != null ? GlimmerProfile.ModelId : qwen4 ? QwenPlannerProfile.ModelId : inkling ? InklingProfile.ModelId : "qwen-local";

            var v2 = ReleaseProfile.AgentV2;
            var environment = new Dictionary<string, string>
            {
                ["XDG_DATA_HOME"] = Path.Combine(paths.Root, "agent-data"), ["XDG_STATE_HOME"] = Path.Combine(paths.Root, "agent-state"),
                ["XDG_CACHE_HOME"] = Path.Combine(paths.Root, "agent-cache"), ["XDG_CONFIG_HOME"] = Path.Combine(paths.Root, "agent-config"),
                ["OPENCODE_CONFIG_CONTENT"] = AgentConfiguration.Build(ModelPort, modelKey, instruction, context, agentTuning,
                    agentModelName, agentModelId, mode, vision: basalt),
                [v2 ? "OPENCODE_PASSWORD" : "OPENCODE_SERVER_PASSWORD"] = AgentPassword,
                ["OPENCODE_DISABLE_AUTOUPDATE"] = "true", ["OPENCODE_DISABLE_LSP_DOWNLOAD"] = "true", ["OPENCODE_DISABLE_DEFAULT_PLUGINS"] = "true",
                ["OPENCODE_DISABLE_SHARE"] = "true", ["DO_NOT_TRACK"] = "1", ["OTEL_SDK_DISABLED"] = "true",
                ["PATH"] = Path.GetDirectoryName(paths.GitExe) + ";" + Path.GetDirectoryName(paths.NodeExe) + ";" + Environment.GetEnvironmentVariable("PATH")
            };
            foreach (var (key, value) in gitEnvironment) environment[key] = value;
            if (v2)
            {
                environment["OPENCODE_CONFIG_CONTENT"] = AgentConfiguration.ForV2(environment["OPENCODE_CONFIG_CONTENT"]);
                environment["FORJA_LOCAL_API_KEY"] = modelKey;
                foreach (var name in new[] { "XDG_DATA_HOME", "XDG_CONFIG_HOME", "XDG_CACHE_HOME", "XDG_STATE_HOME" })
                    environment[name] = Path.Combine(environment[name], "v2");
            }
            await StartAgentAsync(workingDirectory, environment, v2, ct);
            activeModel = agentModelId;
            agentProfile = agentKey;
            var history = History!;
            if (v2 && ChatMigration.Needed(paths))
            {
                loadProgress = new(3, "Importando los chats anteriores", "Se conserva el historial original.");
                SetState(RuntimeState.Loading, loadProgress.Title);
                await ChatMigration.RunAsync(paths, client, history, ct);
            }
            settings.LastProject = selectedProject;
            paths.SaveSettings(settings);
            SetState(RuntimeState.Ready, $"IA lista. {agentModelName} está cargado.");
            return selectedChat == null ? await history.ResumeAsync(selectedProject, ct) : await history.SelectedAsync(selectedProject, selectedChat, ct);
        }
        catch (Exception ex)
        {
            await StopOwnedAsync();
            SetState(ex is OperationCanceledException ? RuntimeState.Stopped : RuntimeState.Error, ex is OperationCanceledException ? "Inicio cancelado." : ex.Message);
            throw;
        }
        finally { gate.Release(); }
    }

    private async Task StartAgentAsync(string folder, Dictionary<string, string> environment, bool v2, CancellationToken ct)
    {
        var arguments = new List<string> { "serve", "--hostname", "127.0.0.1", "--port", AgentPort.ToString() };
        if (!v2) arguments.Add("--pure");
        agent = OwnedProcess.Start(paths.AgentExe, arguments.ToArray(), folder, NewLog("agente"), environment);
        var auth = "Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("opencode:" + AgentPassword));
        await agent.WaitForReadyAsync(client, new($"http://127.0.0.1:{AgentPort}/{(v2 ? "api/info" : "global/health")}"), auth, TimeSpan.FromMinutes(1), ct);
        History = new ChatHistory(paths, client, AgentPort, AgentPassword, v2);
    }

    internal static OwnedProcess LaunchBasalt(AppPaths paths, string modelPath, int gpu, int context, int port, string key, string log, long freeMiB, QwenReasoning level, BasaltCandidate? candidate = null, bool ada = false)
    {
        if (candidate != null)
        {
            if (!candidate.Available)
                throw new InvalidOperationException("Falta Basalt 0.12 local. Desmarcá la prueba para volver a 0.10.");
            Directory.CreateDirectory(candidate.Data);
        }
        var args = BasaltProfile.Arguments(paths, modelPath, gpu, context, port, key, freeMiB, level, candidate, ada);
        var adapter = Path.Combine(AppContext.BaseDirectory, "basalt_chat.py");
        if (!File.Exists(adapter))
            throw new FileNotFoundException("Falta el adaptador de razonamiento de Qwen4.", adapter);
        args = candidate?.AdapterArguments(adapter, args) ?? ["-B", adapter, .. args.Skip(3)];
        var environment = new Dictionary<string, string>
            {
                ["FORJA_SETTINGS"] = paths.SettingsFile,
                ["FORJA_REASONING"] = System.Text.Json.JsonSerializer.Serialize(
                    Enum.GetValues<QwenReasoning>().Select(value =>
                    {
                        var profile = BasaltProfile.Reasoning(value);
                        return new { profile.Effort, profile.Budget };
                    })),
                ["FORJA_PREFIX_DIR"] = Path.Combine(candidate?.Data ?? paths.Root, "chat-prefix"),
                ["PATH"] = paths.InklingCudaDirectory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"),
                ["PYTHONUTF8"] = "1", ["CUDA_DEVICE_ORDER"] = "PCI_BUS_ID"
            };
        if (candidate != null) environment["USERPROFILE"] = candidate.Data;
        return OwnedProcess.Start(BasaltProfile.Python(paths, ada), args, candidate?.Root ?? BasaltProfile.Root(paths, ada), log, environment);
    }

    public async Task StopAsync()
    {
        await gate.WaitAsync();
        try { SetState(RuntimeState.Stopping, "Deteniendo la IA y liberando la GPU..."); await StopOwnedAsync(); SetState(RuntimeState.Stopped, "IA detenida. Tus chats y archivos siguen guardados."); }
        finally { gate.Release(); }
    }
    private async Task StopOwnedAsync()
    {
        CancelPreload();
        await CloseBridgeAsync();
        History = null;
        BeforeLoad = null;
        var previousAgent = agent; agent = null;
        var previousModel = model; model = null;
        try { if (previousAgent is not null) await previousAgent.DisposeAsync(); }
        finally { if (previousModel is not null) await previousModel.DisposeAsync(); }
        AgentPassword = "";
    }
    public bool ModelReady => model is { HasExited: false };
    public bool ProcessesHealthy => State == RuntimeState.Ready && ModelReady && agent is { HasExited: false };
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
