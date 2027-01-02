using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class MainWindow : Window
{
    private readonly AppPaths paths;
    private AppSettings settings;
    private readonly HttpClient http = new(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.None, MaxConnectionsPerServer = 32, ConnectTimeout = TimeSpan.FromSeconds(15) }) { Timeout = Timeout.InfiniteTimeSpan };
    private readonly Provisioner provisioner;
    private readonly RuntimeSupervisor runtime;
    private readonly VisualPane visualPane;
    private bool switchingWorkspace;
    private readonly DispatcherTimer healthTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer memoryTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly CancellationTokenSource memoryLifetime = new();
    private bool readingMemory;
    private HardwareReport? hardware;
    private CancellationTokenSource? operation;
    private CancellationTokenSource? dictation;
    private readonly ReplySpeech speech = new();
    private readonly DispatcherTimer replyTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private long readFrom;
    private string? spokenSession;
    private bool checkingReply;
    private int speechGeneration;
    private readonly VoiceConversation conversation = new();
    private bool microphoneOpen;

    private static readonly Geometry MicGeometry = Geometry.Parse("M12,14 A3,3 0 0,0 15,11 V5 A3,3 0 0,0 9,5 V11 A3,3 0 0,0 12,14 Z M17,11 C17,13.76 14.76,16 12,16 C9.24,16 7,13.76 7,11 H5 C5,14.53 7.61,17.43 11,17.92 V21 H13 V17.92 C16.39,17.43 19,14.53 19,11 H17 Z");
    private static readonly Geometry StopGeometry = Geometry.Parse("M6,6 H18 V18 H6 Z");
    private static readonly Brush IdleButtonBrush = new SolidColorBrush(Color.FromRgb(48, 49, 53));
    private static readonly Brush RecordingButtonBrush = new SolidColorBrush(Color.FromRgb(0xB8, 0x3B, 0x3B));
    private static readonly Brush ActiveTealBrush = new SolidColorBrush(Color.FromRgb(0x08, 0x7F, 0x70));
    private TaskCompletionSource? operationFinished;
    private string? pendingInstaller;
    private AppUpdate? availableUpdate;
    private Func<bool>? closeConfirmationForTest;
    private bool preparing, preparationPaused;
    private bool busy, closing, exiting, browserReady, synchronizingProfile = true, populatingContext, populatingMode;
    public MainWindow(AppPaths paths)
    {
        InitializeComponent(); System.Windows.Controls.ToolTipService.SetShowOnDisabled(StartButton, true); NativeWindowTheme.Attach(this); this.paths = paths; settings = paths.LoadSettings();
        provisioner = new(paths, new VerifiedDownloader(http)); runtime = new(paths, http);
        InstalledVersion.Text = $"Forja 50  ·  {ReleaseProfile.Version}";
        SyncInstalledGlimmer();
        if (!AmdEdition.Enabled) PreviewKeyDown += ChatShortcut;
        replyTimer.Tick += CheckReply;
        Deactivated += (_, _) =>
        {
            if (microphoneOpen) dictation?.Cancel();
            if (conversation.Active) EndConversation();
        };
        Closed += (_, _) => { replyTimer.Stop(); speech.Dispose(); };
        var qwenVoice = new QwenVoice(paths);
        ReplyVoice[] voices =
        [
            new("none", "Ninguno"),
            new("pocket-spanish-Assistant", "Estilo JARVIS · CPU", new PocketVoice(paths)),
            new(QwenVoice.Deep, "Relator grave · Qwen3", Qwen: qwenVoice),
            new(QwenVoice.Warm, "Narradora cálida · Qwen3", Qwen: qwenVoice)
        ];
        VoiceChoice.ItemsSource = voices;
        UpdateVoiceUiState();
        visualPane = new(paths, () => settings, http, () => hardware?.SelectedGpu, RunOperationAsync,
            message => StatusLabel.Text = message, () => { UpdateConfigurationSummary(); if (IsLoaded) RefreshControls(); }, p =>
            { if (closing) return; StatusLabel.Text = p.Stage.Split(" · hasta", StringSplitOptions.None)[0]; Progress.IsIndeterminate = p.Percentage is null; if (p.Percentage is { } percent) Progress.Value = percent; DetailLabel.Text = p.Stage.StartsWith("Iniciando ComfyUI") ? "Modelos verificados. Esperando al motor local. Podés cancelar el inicio." : p.Stage.StartsWith("Generando") ? "Tu creación se está procesando en este equipo." : p.TransferDetails; });
        VisualContainer.Children.Add(visualPane);
        LicenseCheck.IsChecked = settings.LicenseAccepted;
        runtime.StateChanged += (state, message) => Dispatcher.Invoke(() =>
        {
            if (state == RuntimeState.Error) personal?.Incident("Programación");
            if (state is RuntimeState.Stopped or RuntimeState.Error && PermissionChoice.SelectedIndex == (int)PermissionMode.Full)
                PermissionChoice.SelectedIndex = (int)PermissionMode.Automatic;
            StatusLabel.Text = message;
            if (!closing && !exiting)
            {
                memoryTimer.Interval = TimeSpan.FromSeconds(state is RuntimeState.Loading or RuntimeState.Stopping || state == RuntimeState.Ready && BasaltAda.Active(settings) ? 1 : 4);
                UpdateChatMemory(null, null);
                if (state is RuntimeState.Ready or RuntimeState.Stopped or RuntimeState.Error)
                    _ = RefreshMemoryAsync();
            }
            UpdateConfigurationSummary();
        });
        PermissionChoice.SelectedIndex = (int)settings.Permissions;
        ApplyModeToUi();
        ApplyWorkspaceToUi();
        // Choose the first frame before Loaded yields to hardware detection.
        var historyTest = App.Argument("--smoke-history") != null && App.Argument("--data-root") != null;
        var normalLaunch = !App.Arguments.Any(arg => arg.StartsWith("--smoke-") || arg.StartsWith("--preview"));
        if (!AmdEdition.Enabled && CanBrowse && (historyTest || normalLaunch && provisioner.IsPrepared(settings)))
            SetChatLayout(true, opening: true);
        else SetDesk(false);
        Loaded += async (_, _) =>
        {
            if (AmdEdition.Enabled) { await LoadAmdAsync(); return; }
            if (App.Argument("--smoke-visual") is { } visualReport && App.Argument("--data-root") is not null)
            { await SmokeVisualModesAsync(visualReport); exiting = true; Close(); return; }
            if (App.Argument("--smoke-cleanup-all") is { } cleanupReport && App.Argument("--data-root") is not null)
            {
                await SmokeCleanupAllAsync(cleanupReport);
                exiting = true; Close(); return;
            }
            if (App.Argument("--smoke-github") is { } githubReport && App.Argument("--data-root") is not null)
            {
                await SmokeGitHubAsync(githubReport);
                exiting = true; Close(); return;
            }
            if (App.Argument("--smoke-gpu-profiles") is { } profileReport && App.Argument("--data-root") is not null)
            {
                SmokeGpuProfiles(profileReport);
                exiting = true; Close(); return;
            }
#if FORJA_DEVELOPMENT
            preferGlimmer = normalLaunch;
#endif
            await InspectHardwareAsync();
            if (settings.Mode == AppMode.Visual) ApplyWorkspaceToUi();
            if (App.Arguments.Contains("--preview-visual")) { settings.Mode = AppMode.Visual; ApplyWorkspaceToUi(); RefreshControls(); }
            if (App.Argument("--smoke-browser-cleanup") is { } browserReport && App.Argument("--data-root") is not null)
            {
                try
                {
                    var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(paths.Root, "browser"));
                    await Chat.EnsureCoreWebView2Async(environment); browserReady = true;
                    await ReleaseBrowserForCleanupAsync();
                    new StorageCleanup(paths, settings).Delete([StorageCategory.Conversations]);
                    if (Directory.Exists(Path.Combine(paths.Root, "browser"))) throw new IOException("El caché del navegador sigue presente.");
                    AppPaths.AtomicWrite(browserReport, "{\"status\":\"PASS\",\"browserClosed\":true,\"cacheDeleted\":true,\"modelStarted\":false}");
                    Close();
                }
                catch (Exception error) { AppPaths.AtomicWrite(browserReport, System.Text.Json.JsonSerializer.Serialize(new { status = "FAIL", error = error.Message })); Close(); }
                return;
            }
            if (App.Argument("--smoke-close") is { } closeResult)
            {
                var pauseDownload = App.Arguments.Contains("--pause-download");
                var declineClose = App.Arguments.Contains("--decline-close");
                var declineObserved = false;
                var confirmationCalls = 0;
                closeConfirmationForTest = () => !declineClose || ++confirmationCalls > 1;
                var duringOperation = App.Arguments.Contains("--close-during-operation") || pauseDownload;
                var rejectContext = App.Arguments.Contains("--reject-invalid-context");
                var cancellationObserved = false;
                if (rejectContext)
                {
                    settings.EngineMode = EngineMode.KvMem; settings.UseRecommendedProfile = false; settings.ContextTokens = 65536;
                    ApplyModeToUi(); settings.Tuning.HistoryTokens = 32768;
                    ContextChoice.SelectedIndex = 1; ContextChoice.SelectedIndex = 0;
                }
                Closed += (_, _) =>
                {
                    if (!File.Exists(closeResult)) AppPaths.AtomicWrite(closeResult, System.Text.Json.JsonSerializer.Serialize(new { status = declineClose && !declineObserved || duringOperation && !cancellationObserved || rejectContext && (settings.ContextTokens != 65536 || ContextChoice.SelectedIndex != 1) ? "FAIL" : "PASS", scenario = declineClose ? "decline-then-confirm" : rejectContext ? "invalid-context-rejected" : duringOperation ? "cancel-operation-and-close" : App.Arguments.Contains("--repeat-close") ? "repeated-close" : "first-close", date = DateTimeOffset.Now }, AppPaths.JsonOptions));
                };
                if (pauseDownload) preparing = true;
                if (duringOperation) _ = RunOperationAsync(async ct =>
                {
                    try { await Task.Delay(Timeout.Infinite, ct); }
                    catch (OperationCanceledException) { cancellationObserved = true; throw; }
                });
                _ = Dispatcher.BeginInvoke(new Action(async () =>
                {
                    if (pauseDownload)
                    {
                        var hadPauseButton = Equals(CancelButton.Content, "Pausar");
                        CancelButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                        await operationFinished!.Task; preparing = false; RefreshControls();
                        if (!hadPauseButton || !preparationPaused || !Equals(PrepareButton.Content, "Reanudar preparación"))
                            AppPaths.AtomicWrite(closeResult, "{\"status\":\"FAIL\",\"error\":\"Controles de pausa incorrectos\"}");
                    }
                    if (declineClose)
                    {
                        Close(); await Task.Delay(100);
                        declineObserved = IsVisible && !closing && !exiting && !cancellationObserved && confirmationCalls == 1;
                        Close();
                    }
                    else if (App.Arguments.Contains("--repeat-close")) { Close(); Close(); }
                    else SystemCommands.CloseWindow(this);
                }));
                return;
            }
            if (App.Argument("--preview-advanced") is { } advancedImage)
            {
                Window dialog = new AdvancedSettingsWindow(settings);
                dialog.Owner = this; dialog.Show(); await Task.Delay(300); dialog.UpdateLayout();
                var visual = (FrameworkElement)dialog.Content;
                var bitmap = new RenderTargetBitmap((int)visual.ActualWidth, (int)visual.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                var drawing = new DrawingVisual(); using (var dc = drawing.RenderOpen()) dc.DrawRectangle(new VisualBrush(visual), null, new Rect(0, 0, visual.ActualWidth, visual.ActualHeight));
                bitmap.Render(drawing); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(advancedImage))!); using (var output = File.Create(advancedImage)) png.Save(output);
                dialog.Close(); exiting = true; Close(); return;
            }
            if (App.Argument("--smoke-chat") is { } smokeFolder)
            {
                await SmokeChatAsync(smokeFolder);
                return;
            }
            if (App.Argument("--smoke-history") is { } historyReport && App.Argument("--data-root") != null)
            {
                await SmokeHistoryAsync(historyReport);
                return;
            }
            if (App.Argument("--preview") is { } image)
            {
                await Task.Delay(500); UpdateLayout();
                var visual = (FrameworkElement)Content;
                var bitmap = new RenderTargetBitmap((int)visual.ActualWidth, (int)visual.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(visual); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(image))!); using (var output = File.Create(image)) png.Save(output);
                exiting = true; Close(); return;
            }
            if (!closing)
            {
                updateTimer.Tick += async (_, _) => await CheckForUpdatesInBackgroundAsync();
                updateTimer.Start();
                _ = CheckForUpdatesInBackgroundAsync();
            }
            if (!closing && !busy && CanBrowse && provisioner.IsPrepared(settings))
                await RunOperationAsync(OpenHistoryAsync);
            if (!closing && OpeningHistory.IsVisible)
            {
                SetChatVisible(false);
                WelcomePane.Visibility = Visibility.Visible;
                RefreshControls();
            }
        };
        healthTimer.Tick += async (_, _) =>
        {
            if (lightChat != null) RefreshGromi();
            if (!closing && lightChat is { HasExited: true })
            {
                await StopLightChatAsync();
                MessageBox.Show(this, "El chat ligero se detuvo. Podés volver a iniciarlo desde el menú Gromi.", "Gromi");
            }
            if (!busy && !closing && visualPane.IsActive && !visualPane.IsReady)
            { await visualPane.StopAsync(); StatusLabel.Text = "El motor visual se detuvo. Tus creaciones están guardadas; revisá Diagnóstico antes de iniciar otra vez."; RefreshControls(); }
            if (!busy && !closing && runtime.State == RuntimeState.Ready && !runtime.ProcessesHealthy)
            {
                SetChatVisible(false); WelcomePane.Visibility = Visibility.Visible;
                await runtime.StopAsync(); StatusLabel.Text = "Un componente de la IA se detuvo. Podés revisar los registros y volver a iniciar."; RefreshControls();
            }
        };
        healthTimer.Start(); Closing += Window_Closing;
        verificationTimer.Tick += async (_, _) => await VerifyCurrentTurnAsync();
        verificationTimer.Start();
        Closed += (_, _) => verificationTimer.Stop();
        memoryTimer.Tick += async (_, _) => await RefreshDashboardAsync(); memoryTimer.Start();
        Closed += (_, _) => { updateTimer.Stop(); memoryTimer.Stop(); memoryLifetime.Cancel(); memoryLifetime.Dispose(); };
        UpdateConfigurationSummary(); synchronizingProfile = false;
        if (AmdEdition.Enabled) ConfigureAmdHome();
    }
    private async Task SmokeHistoryAsync(string report)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var ct = timeout.Token;
            var project = Path.Combine(paths.Root, "workspace");
            if (!OpeningHistory.IsVisible || !ChatSidebar.IsVisible || SettingsSidebar.IsVisible ||
                WelcomePane.IsVisible || StatusPanel.IsVisible || runtime.ModelReady)
                throw new InvalidOperationException("El arranque mostró la configuración antes del historial.");
            var home = await runtime.BrowseAsync(project, ct);
            var history = runtime.History!;
            if (home != history.Home || (await history.ListAsync("", ct, true)).Length != 0)
                throw new InvalidOperationException("La prueba requiere un historial vacío.");
            var first = await history.NewAsync(project, ct);
            var id = AgentConfiguration.SessionId(new Uri(first), runtime.AgentPort, "")!;
            await history.NewAsync(project, ct);
            history.Remember((await history.GetAsync(id, ct))!);
            settings.LastProject = project;
            await runtime.StopAsync();
            await RunOperationAsync(OpenHistoryAsync);
            while (CurrentSession() != id || !Chat.IsVisible || recentChats.Length != 2 ||
                   await Chat.CoreWebView2.ExecuteScriptAsync("document.getElementById('composer')?.hidden && document.getElementById('progress')?.textContent.includes('IA apagada')") != "true")
                await Task.Delay(150, ct);
            if (OpeningHistory.IsVisible || !ChatSidebar.IsEnabled || SettingsSidebar.IsVisible ||
                runtime.ModelReady || !runtime.Browsing || !StartButton.IsVisible || StopButton.IsVisible ||
                !ChatNavigation.IsEnabled || !ChatGroups.IsEnabled || !ChatMemory.IsVisible ||
                await runtime.History!.SelectedAsync(project, id, ct) != Chat.Source!.AbsoluteUri)
                throw new InvalidOperationException("El inicio no conservó el chat en modo lectura.");
            var originalPage = Chat.Source;
            var stayedInChat = false;
            await RunOperationAsync(token => StartFromHistoryAsync(async () =>
            {
                await Task.Yield();
                stayedInChat = Chat.IsVisible && Chat.Source == originalPage && !WelcomePane.IsVisible &&
                    !SettingsSidebar.IsVisible && ModelStartup.IsVisible && CancelStartup.IsVisible;
                var stage = new ModelLoadProgress(2, "Cargando Qwen4 en la GPU", "RTX 5080 · Contexto de 128K");
                ShowLoadProgress(stage, 63);
                if (StartupBar.IsIndeterminate || StartupBar.Value != 63 || StartupMetrics.Text != "63 %")
                    throw new InvalidOperationException("Falta el porcentaje de carga.");
                CapturePreview(ModelStartup, "carga.png", "--preview-load");
                ShowLoadProgress(stage, null);
                if (!StartupBar.IsIndeterminate || StartupMetrics.Text.Length > 0)
                    throw new InvalidOperationException("Se mostró un porcentaje sin medición.");
                CancelStartup.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                token.ThrowIfCancellationRequested();
                throw new InvalidOperationException("El botón no canceló el inicio.");
            }, project, id, token));
            while (CurrentSession() != id && runtime.Browsing) await Task.Delay(100, ct);
            if (!stayedInChat || !runtime.Browsing || ModelStartup.IsVisible || !StartButton.IsVisible ||
                SettingsSidebar.IsVisible || !Chat.IsVisible || StatusPanel.IsVisible)
                throw new InvalidOperationException("La cancelación no conservó la conversación.");
            var flashedSettings = false;
            void ObserveSettings(object sender, DependencyPropertyChangedEventArgs args)
                => flashedSettings |= (bool)args.NewValue;
            WelcomePane.IsVisibleChanged += ObserveSettings;
            SettingsSidebar.IsVisibleChanged += ObserveSettings;
            await RunOperationAsync(StopInChatAsync);
            WelcomePane.IsVisibleChanged -= ObserveSettings;
            SettingsSidebar.IsVisibleChanged -= ObserveSettings;
            while (CurrentSession() != id && runtime.Browsing) await Task.Delay(100, ct);
            if (flashedSettings || !runtime.Browsing || !Chat.IsVisible || ModelStartup.IsVisible || !StartButton.IsVisible)
                throw new InvalidOperationException("Detener la IA no conservó la vista de chat.");
            if (UpdateBadge.IsVisible) throw new InvalidOperationException("Aviso sin actualización.");
            var fixture = new AppUpdate("9.9.9-dev", AppUpdates.ReleasesUrl,
                new("update", "Prueba", "https://example.invalid/test", new string('0', 64), "fixture.exe"));
            if (updateTimer.Interval != TimeSpan.FromMinutes(30))
                throw new InvalidOperationException("Intervalo de actualización incorrecto.");
            var checks = 0;
            Task<AppUpdate?> SimulateRelease(CancellationToken _) =>
                Task.FromResult<AppUpdate?>(++checks == 1 ? null : fixture);
            await CheckForUpdatesInBackgroundAsync(SimulateRelease);
            if (UpdateBadge.IsVisible) throw new InvalidOperationException("Aviso prematuro.");
            await CheckForUpdatesInBackgroundAsync(SimulateRelease);
            await CheckForUpdatesInBackgroundAsync(SimulateRelease);
            if (checks != 2) throw new InvalidOperationException("No se respetó el aviso pendiente.");
            UpdateLayout();
            if (!UpdateArrow.IsVisible || RestartArrow.IsVisible || !UpdateBadge.IsEnabled || UpdateBadge.ActualWidth < 25 ||
                UpdateBadge.PointToScreen(new Point()).X < DeskIdentity.PointToScreen(new Point(DeskIdentity.ActualWidth, 0)).X)
                throw new InvalidOperationException("Falta el indicador de descarga junto al usuario.");
            ShowDownloadProgress(new("Descargando", 42, 100));
            UpdateLayout();
            if (!DownloadSpinner.IsVisible || BadgeCaption.Text != "42%" || RestartArrow.IsVisible ||
                (SystemParameters.ClientAreaAnimation && !SpinnerRotation.HasAnimatedProperties))
                throw new InvalidOperationException("Falta el progreso de descarga.");
            ShowDownloadProgress(new("Verificando integridad"));
            if (BadgeCaption.Text != "Verificando") throw new InvalidOperationException("Falta el estado de verificación.");
            ShowUpdateBadge(fixture, false);
            if (SpinnerRotation.HasAnimatedProperties || installerReady) throw new InvalidOperationException("La cancelación no restableció el aviso.");
            ShowUpdateBadge(fixture, true);
            UpdateLayout();
            if (!RestartArrow.IsVisible || UpdateArrow.IsVisible || pendingInstaller != null || BadgeCaption.Text != "Reiniciar")
                throw new InvalidOperationException("La descarga debe esperar al segundo clic.");
            ShowUpdateBadge(null, false);
            if (UpdateBadge.IsVisible || installerReady) throw new InvalidOperationException("El aviso no se ocultó.");
            await SmokeProfileAsync();
            AppPaths.AtomicWrite(report, "PASS historial sin IA, selección, reapertura, aviso de actualización y perfil local");
        }
        catch (Exception e) { AppPaths.AtomicWrite(report, "FAIL " + e.Message + " " + StatusLabel.Text); }
        finally { await runtime.DisposeAsync(); Chat.Dispose(); exiting = true; Close(); }
    }

    private async Task SmokeChatAsync(string folder)
    {
        Directory.CreateDirectory(folder);
        try
        {
            if (hardware?.Problem is { } problem) throw new InvalidOperationException(problem);
            var gpu = hardware?.SelectedGpu ?? throw new InvalidOperationException("Falta GPU compatible.");
            if (gpu.FreeMiB < 13000) throw new InvalidOperationException("Falta liberar la GPU antes de la prueba de interfaz.");
            bool ShowsModel(string text) => runtime.Glimmer != null ? text.Contains("Glimmer")
                : runtime.Candidate != null ? text.Contains("Qwen4") && ChatEngine.Text.Contains("Basalt 0.12")
                : text.Contains("Qwen") || text.Contains("Inkling");
#if FORJA_DEVELOPMENT
            if (App.Argument("--smoke-engine") is { } engine)
            {
                if (App.Argument("--data-root") == null || !BasaltCandidate.Supports(settings, gpu) ||
                    !ModeChoice.IsEnabled || App.Argument("--smoke-preload") != null)
                    throw new InvalidOperationException("La prueba requiere datos aislados y el selector local disponible.");
                AdvancedModels.IsChecked = engine == "basalt12";
                ModeChoice.SelectedValue = engine switch
                {
                    "glimmer" when GlimmerAvailable() => ModelId.Glimmer,
                    "basalt12" when OptimizedBasalt.Available => ModelId.Candidate,
                    "basalt10" => ModelId.Fast,
                    _ => throw new InvalidOperationException("Motor de prueba no disponible.")
                };
                if ((runtime.Glimmer != null) != (engine == "glimmer") || (runtime.Candidate != null) != (engine == "basalt12"))
                    throw new InvalidOperationException("No se activó el motor solicitado.");
                if (!string.IsNullOrWhiteSpace(settings.LastProject) || settings.Permissions != PermissionMode.ReadOnly)
                    throw new InvalidOperationException("La prueba requiere un perfil de solo lectura sin proyecto previo.");
                var budget = App.Arguments.Contains("--smoke-experts-625") ? 6.25m :
                    App.Arguments.Contains("--smoke-experts-6") ? 6m : 7m;
                if (budget != 7 && (engine != "basalt12" || !App.Arguments.Contains("--smoke-read")))
                    throw new InvalidOperationException("El presupuesto reducido requiere una lectura con Basalt 0.12.");
                if (runtime.Candidate != null) runtime.Candidate = new BasaltCandidate(GlimmerArtifacts, paths, budget);
                if (App.Arguments.Contains("--smoke-draft-vision"))
                {
                    if (engine != "glimmer" || !App.Arguments.Contains("--smoke-images") || !App.Arguments.Contains("--smoke-read"))
                        throw new InvalidOperationException("El ensayo de anillos requiere Glimmer con lectura e imágenes.");
                    runtime.Glimmer = new GlimmerProfile(GlimmerArtifacts, testDraftVision: true,
                        testDirectTools: App.Arguments.Contains("--smoke-direct-tools"),
                        testPrepare: App.Arguments.Contains("--smoke-prepare-vision"));
                }
                if (App.Argument("--smoke-prefix-chat") is { } variant)
                {
                    if (engine != "glimmer" || variant is not ("muse-decode" or "muse-text-first" or "muse-progress" or "muse-release") ||
                        !App.Arguments.Contains("--smoke-cold-pack") || !App.Arguments.Contains("--smoke-paired-read") ||
                        !App.Arguments.Contains("--smoke-read") || !App.Arguments.Contains("--smoke-code-images"))
                        throw new InvalidOperationException("Se requiere el ensayo de prefijo con lectura y dos lotes.");
                    var profile = new GlimmerProfile(paths.Root, testPackDirectory: paths.ModelDirectoryPath(settings));
                    var source = Path.Combine(GlimmerArtifacts, variant, "muse.exe");
                    Directory.CreateDirectory(Path.GetDirectoryName(profile.Binary)!);
                    File.Copy(source, profile.Binary, overwrite: false);
                    runtime.Glimmer = profile;
                }
                else if (engine == "glimmer" && App.Arguments.Contains("--smoke-cold-pack") && App.Arguments.Contains("--smoke-read"))
                    runtime.Glimmer = new GlimmerProfile(GlimmerArtifacts, testPackDirectory: paths.ModelDirectoryPath(settings));
                settings.LastProject = Directory.CreateDirectory(Path.Combine(paths.Root, "workspace")).FullName;
            }
#endif
            var url = await runtime.StartAsync(settings, gpu, settings.LastProject, CancellationToken.None);
            if (App.Argument("--smoke-preload") is { } count)
            {
                await SmokePreloadAsync(folder, url, int.Parse(count));
                return;
            }
            await OpenChatAsync(url);
            var deadline = DateTime.UtcNow.AddSeconds(60);
            string body = "";
            while (DateTime.UtcNow < deadline)
            {
                await Task.Delay(1000);
                try { body = System.Text.Json.JsonSerializer.Deserialize<string>(await Chat.CoreWebView2.ExecuteScriptAsync("document.body ? document.body.innerText : ''").WaitAsync(TimeSpan.FromSeconds(5))) ?? ""; }
                catch (TimeoutException) { continue; }
                if (ShowsModel(body) && (body.Contains("Nueva sesión") || body.Contains("New session") || body.Contains("Pregunta lo que quieras") || body.Contains("¿En qué trabajamos?"))) break;
            }
            await File.WriteAllTextAsync(Path.Combine(folder, "chat-visible.txt"), body);
            await File.WriteAllTextAsync(Path.Combine(folder, "chat-location.txt"), Chat.Source?.AbsoluteUri ?? "sin dirección");
            if (!Chat.IsVisible || ChatLanding.IsVisible || CurrentSession() is null)
                throw new InvalidDataException("El chat está oculto o no tiene sesión activa.");
            await using (var capture = File.Create(Path.Combine(folder, "chat.png"))) await Chat.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, capture).WaitAsync(TimeSpan.FromSeconds(10));
            if (!ShowsModel(body) || body.Contains("Unauthorized", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("El chat no mostró el modelo local autenticado.");
#if FORJA_DEVELOPMENT
            if (App.Arguments.Contains("--smoke-read"))
            {
                await SmokeReadToolAsync(folder);
                if (App.Arguments.Contains("--smoke-images")) await SmokeVisionAsync(folder);
            }
#endif
            AppPaths.AtomicWrite(Path.Combine(folder, "resultado.json"), System.Text.Json.JsonSerializer.Serialize(new { status = "PASS", gpu = gpu.Name, context = settings.ContextTokens, bodyCharacters = body.Length, date = DateTimeOffset.Now }, AppPaths.JsonOptions));
        }
        catch (Exception ex)
        {
            LogError(ex); Environment.ExitCode = 1;
            AppPaths.AtomicWrite(Path.Combine(folder, "resultado.json"), System.Text.Json.JsonSerializer.Serialize(new { status = "FAIL", error = ex.Message }, AppPaths.JsonOptions));
        }
        finally { await runtime.StopAsync(); await runtime.DisposeAsync(); healthTimer.Stop(); Chat.Dispose(); http.Dispose(); exiting = true; Close(); }
    }
    private async Task SmokeGitHubAsync(string report)
    {
        try
        {
            var fixture = new AppPaths(Path.Combine(paths.Root, "github-fixture"));
            Directory.CreateDirectory(fixture.GitHubCredentialStore);
            foreach (var file in new[] { fixture.GitExe, fixture.GitHubCredentialExe }) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, "fixture"); }
            var connection = new GitHubConnection(fixture, (_, _) => Task.FromResult(new GitHubCommandResult(0, "fixture-user\n")));
            var window = new GitHubWindow(fixture, new(), http, connection) { Owner = this };
            window.Show(); await window.Ready;
            if (!window.IsSignedIn || window.CanConnect || !window.AccountText.Contains("fixture-user")) throw new IOException("Estado de cuenta incorrecto.");
            window.Close();
            AppPaths.AtomicWrite(report, "{\"status\":\"PASS\",\"oauthStarted\":false,\"gpuStarted\":false}");
        }
        catch (Exception error) { AppPaths.AtomicWrite(report, System.Text.Json.JsonSerializer.Serialize(new { status = "FAIL", error = error.ToString() })); }
    }
    private async Task SmokeCleanupAllAsync(string report)
    {
        try
        {
            settings.LastProject = Path.Combine(paths.Root, "proyecto-preservado"); Directory.CreateDirectory(settings.LastProject);
            var projectFile = Path.Combine(settings.LastProject, "trabajo.txt"); File.WriteAllText(projectFile, "conservar");
            paths.SaveSettings(settings);
            foreach (var file in new[] { paths.ActiveModelPath(settings), paths.NinferEngineExe(settings), Path.Combine(paths.GitHubCredentialStore, "fixture"), paths.GitHubAccountFile })
            { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, "fixture"); }
            if (App.Arguments.Contains("--initialize-browser"))
            {
                var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(paths.Root, "browser"));
                await Chat.EnsureCoreWebView2Async(environment); browserReady = true;
            }
            await ReleaseBrowserForCleanupAsync();
            new StorageCleanup(paths, settings).Delete(Enum.GetValues<StorageCategory>());
            RefreshAfterStorageCleanup(true);
            if (!IsVisible || closing || !File.Exists(projectFile) || !string.IsNullOrEmpty(settings.LastProject) || LicenseCheck.IsChecked == true || WelcomePane.Visibility != Visibility.Visible)
                throw new IOException("La limpieza cerró la aplicación o perdió el proyecto/estado inicial.");
            if (App.Arguments.Contains("--initialize-browser"))
            {
                var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(paths.Root, "browser"));
                await Chat.EnsureCoreWebView2Async(environment); browserReady = true;
                await ReleaseBrowserForCleanupAsync();
            }
            AppPaths.AtomicWrite(report, "{\"status\":\"PASS\",\"applicationStayedOpen\":true,\"projectPreserved\":true,\"gpuStarted\":false}");
        }
        catch (Exception error) { AppPaths.AtomicWrite(report, System.Text.Json.JsonSerializer.Serialize(new { status = "FAIL", error = error.ToString() })); }
    }
    private void SmokeGpuProfiles(string report)
    {
        try
        {
            var workspace = WorkspaceDocument.Render(new { engine = "</script>", limit = 131072 });
            if (!workspace.Contains("¿En qué trabajamos?") || !workspace.Contains("window.insertVoice") ||
                workspace.Contains("__CONFIG__") || workspace.Contains(":</script>") || !workspace.Contains("Content-Security-Policy"))
                throw new InvalidDataException("No se pudo preparar el chat de Forja.");
            foreach (var (name, memory, prefill) in new[] { ("NVIDIA GeForce RTX 5080", 16303, 896), ("NVIDIA GeForce RTX 5070 Ti", 16303, 512), ("NVIDIA GeForce RTX 3090", 24576, 512) })
            {
                settings.EngineMode = EngineMode.NInfer5080; settings.UseRecommendedEngine = true; settings.UseRecommendedProfile = true; settings.ContextTokens = 65536;
                settings.AutomaticContext = true;
                hardware = new([new(0, name, memory, memory, "fixture", "GPU-fixture")], 32) { AvailableRamMiB = name.EndsWith("3090") ? 15000 : 19456 };
#if FORJA_DEVELOPMENT
                preferGlimmer = true;
#endif
                ApplyHardwareProfile(); RefreshControls();
                if (BundledGlimmer && hardware.SelectedGpu!.IsRtx50)
                {
                    if (CurrentModel != ModelId.Glimmer || settings.EngineMode != EngineMode.Glimmer ||
                        settings.ContextTokens != 131072 || VerificationTarget().Asset != GlimmerProfile.Model ||
                        !ImportButton.IsEnabled || !ModelFolderButton.IsEnabled || ReasoningPanel.Visibility == Visibility.Visible ||
                        runtime.Glimmer?.Binary != GlimmerProfile.BundledBinary || !VisibleModels().Contains(ModelId.Glimmer))
                        throw new InvalidDataException("Falta el perfil público de Glimmer.");
                    ContextChoice.SelectedIndex = 0;
                    if (settings.ContextTokens != 98304) throw new InvalidDataException("Falta 96K para Glimmer.");
                    ContextChoice.SelectedIndex = ContextOptions.Length;
                    ModeChoice.SelectedValue = ModelId.Fast;
                    ApplyHardwareProfile(); RefreshControls();
                    if (runtime.Glimmer != null || CurrentModel != ModelId.Fast)
                        throw new InvalidDataException("No se conservó Qwen4 en la instalación pública.");
                }
#if FORJA_DEVELOPMENT
                if (GlimmerAvailable())
                {
                    if (runtime.Glimmer != OptimizedGlimmer || settings.ContextTokens != 131072 ||
                        !ConfigurationSummary.Text.Contains("Glimmer") || ReasoningPanel.Visibility != Visibility.Collapsed)
                        throw new InvalidDataException("Falta Glimmer en alto a 128K al abrir.");
                    if (VerificationTarget() != (GlimmerPack, GlimmerProfile.Model) || ModelLocation.Text != GlimmerPack ||
                        ModelFolderButton.IsEnabled || ImportButton.IsEnabled ||
                        ChatMemoryProblem(settings.ContextTokens, hardware with { Gpus = [hardware.SelectedGpu! with { FreeMiB = 14599 }] }) == null)
                        throw new InvalidDataException("Revisar la verificación y el mínimo de VRAM de Glimmer.");
                    ContextChoice.SelectedIndex = 0;
                    if (runtime.Glimmer == null || settings.ContextTokens != 98304)
                        throw new InvalidDataException("No se mantuvo Glimmer en 96K.");
                    ContextChoice.SelectedIndex = ContextOptions.Length;
                    var accepted = settings.LicenseAccepted;
                    ModeChoice.SelectedValue = ModelId.Fast;
                    RefreshControls();
                    if (runtime.Glimmer != null || settings.LicenseAccepted != accepted || !ConfigurationSummary.Text.Contains("Basalt 0.10") ||
                        VerificationTarget().Path != paths.ActiveModelPath(settings))
                        throw new InvalidDataException("No se conservó Qwen4 rápido.");
                }
                else if (runtime.Glimmer != null) throw new InvalidDataException("Glimmer no disponible.");
                preferGlimmer = false;
                if (GlimmerContext.SelectedIndex != 1 || !GlimmerContext.Items.Cast<System.Windows.Controls.ComboBoxItem>()
                    .Select(item => item.Tag as string).SequenceEqual(new[] { "96K", "128K", "192K", "256K", "auto" }))
                    throw new InvalidDataException("Opciones de contexto de Glimmer incorrectas.");
                if (GlimmerPanel.Visibility != Visibility.Collapsed)
                    throw new InvalidDataException("La consola debe estar en opciones avanzadas.");
                if (!name.EndsWith("3090"))
                {
                    AdvancedModels.IsChecked = true;
                    if (OptimizedBasalt.Available)
                    {
                        ModeChoice.SelectedValue = ModelId.Candidate;
                        if (runtime.Candidate == null || runtime.Glimmer != null) throw new InvalidDataException("Falta el candidato de Basalt.");
                    }
                    if (GlimmerAvailable())
                    {
                        ModeChoice.SelectedValue = ModelId.Glimmer;
                        if (runtime.Glimmer == null || runtime.Candidate != null || ReasoningPanel.Visibility != Visibility.Collapsed)
                            throw new InvalidDataException("Falta Glimmer en alto.");
                    }
                    ModeChoice.SelectedValue = ModelId.Fast;
                    AdvancedModels.IsChecked = false;
                    if (runtime.Candidate != null || runtime.Glimmer != null) throw new InvalidDataException("No se recuperó el motor instalado.");
                }
                var beforeGlimmer = settings.ContextTokens;
                GlimmerContext.SelectedIndex = 3;
                GlimmerContext.SelectedIndex = 1;
                if (settings.ContextTokens != beforeGlimmer) throw new InvalidDataException("Glimmer alteró el perfil principal.");
#endif
                if (hardware.Problem is not null || !ConfigurationSummary.Text.Contains(hardware.SelectedGpu!.Profile)) throw new InvalidDataException("Falta el perfil detectado.");
                if (ContextChoice.SelectedIndex != ContextOptions.Length) throw new InvalidDataException("Falta Automático.");
                ContextChoice.SelectedIndex = 1;
                var full = hardware;
                hardware = hardware with { Gpus = [hardware.SelectedGpu! with { FreeMiB = name.EndsWith("3090") ? 19500 : 13599 }] };
                ApplyHardwareProfile();
                if (settings.AutomaticContext || settings.ContextTokens != 131072) throw new InvalidDataException("Se perdió 128K manual.");
                ContextChoice.SelectedIndex = ContextOptions.Length;
                if (!settings.AutomaticContext || settings.ContextTokens != 98304) throw new InvalidDataException("No bajó a 96K automático.");
                hardware = full;
                ApplyHardwareProfile();
                if (settings.ContextTokens != 131072) throw new InvalidDataException("No recuperó 128K automático.");
                if (name.EndsWith("3090"))
                {
                    if (AdvancedModels.Visibility != Visibility.Collapsed ||
                        !VisibleModels().SequenceEqual([ModelId.Qwen, ModelId.Swift]) || CurrentModel != ModelId.Qwen ||
                        settings.ContextTokens != 131072 || ContextChoice.Items.Count != 3 || !ConfigurationSummary.Text.Contains("PolyStrata"))
                        throw new InvalidDataException("La 3090 requiere Qwen4 y Swift con KVMem.");
                    ModeChoice.SelectedValue = ModelId.Swift;
                    foreach (var tokens in new[] { 65536, 32768, 131072 })
                    {
                        ContextChoice.SelectedIndex = Array.IndexOf(ContextOptions, tokens);
                        if (settings.ContextTokens != tokens) throw new InvalidDataException("No se pudo cambiar el contexto de la 3090.");
                        settings.Tuning.Validate(tokens);
                    }
                    if (settings.Tuning.PrefillChunk != prefill || settings.Tuning.HistoryTokens != 98304) throw new InvalidDataException("Se perdió el presupuesto de la 3090.");
                    var advanced = new AdvancedSettingsWindow(settings);
                    if (advanced.ContextTokens != 131072) throw new InvalidDataException("La configuración avanzada perdió 128K.");
                    advanced.Close();
                }
                else if (CurrentModel != ModelId.Fast || settings.ContextTokens != QwenPlannerProfile.ExtendedContext || !ConfigurationSummary.Text.Contains("Basalt NVFP4")) throw new InvalidDataException("Regresión en el perfil RTX 50.");
                else
                {
                    var expected = new List<ModelId> { ModelId.Fast };
                    if (BundledGlimmer) expected.Insert(0, ModelId.Glimmer);
#if FORJA_DEVELOPMENT
                    if (GlimmerAvailable()) expected.Insert(0, ModelId.Glimmer);
#endif
                    if (!VisibleModels().SequenceEqual(expected)) throw new InvalidDataException("Lista principal incorrecta en RTX 50.");
                    AdvancedModels.IsChecked = true;
                    ModeChoice.SelectedValue = ModelId.Uncensored;
                    AdvancedModels.IsChecked = false;
                    if (CurrentModel != ModelId.Uncensored || ModeChoice.SelectedValue is not ModelId.Uncensored)
                        throw new InvalidDataException("Se perdió la selección avanzada de Qwen4 Uncensored.");
                    if (!settings.UseUncensored || ReleaseProfile.ModelFor(settings) != BasaltProfile.Uncensored)
                        throw new InvalidDataException("No se pudo seleccionar Uncensored.");
                    ModeChoice.SelectedValue = ModelId.Fast;
                    if (VisibleModels().Contains(ModelId.Uncensored))
                        throw new InvalidDataException("Uncensored quedó visible con las alternativas cerradas.");
                    if (settings.UseUncensored || ReleaseProfile.ModelFor(settings) != BasaltProfile.Model)
                        throw new InvalidDataException("No se pudo volver a Qwen4.");
                    if (name.EndsWith("5080"))
                    {
                        var previous = settings.ImportedBasaltModel;
                        settings.ImportedBasaltModel = Path.Combine(paths.Root, $"incomplete-{Guid.NewGuid():N}.basalt");
                        try
                        {
                            File.WriteAllBytes(settings.ImportedBasaltModel, [1, 2, 3]);
                            PreferencesSection.SelectedIndex = 3;
                            RefreshControls();
                            if (!VerifyModelButton.IsVisible || !VerifyModelButton.IsEnabled)
                                throw new InvalidDataException("Falta la verificación manual en Archivos del modelo.");
                            VerifyModelButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                            if (!StatusLabel.Text.Contains("no coincide") || !File.Exists(settings.ImportedBasaltModel))
                                throw new InvalidDataException("La verificación manual debe avisar sin borrar el archivo.");
                        }
                        finally
                        {
                            settings.ImportedBasaltModel = previous;
                            PreferencesSection.SelectedIndex = 0;
                            RefreshControls();
                        }
                    }
                    if (VoiceChoice.IsEnabled || VoiceChoice.SelectedItem is not ReplyVoice { Id: "none" }
                        || VoiceChatButton.IsEnabled || DictateButton.IsEnabled || PreviewVoice.IsEnabled || TestMicrophone.IsEnabled || ReadReplies.IsEnabled)
                        throw new InvalidDataException("La voz debe estar bloqueada en 128K.");
                    ContextChoice.SelectedIndex = 0;
                    if (settings.ContextTokens != 98304 || !VoiceChatButton.IsEnabled || !DictateButton.IsEnabled || !VoiceChoice.IsEnabled)
                        throw new InvalidDataException("La voz debe habilitarse al elegir 96K.");
                    VoiceChoice.SelectedItem = VoiceChoice.Items.Cast<ReplyVoice>().First(v => v.Id == QwenVoice.Warm);
                    ContextChoice.SelectedIndex = 1;
                    if (VoiceChoice.SelectedItem is not ReplyVoice { Id: "none" } || settings.ReplyVoice != QwenVoice.Warm)
                        throw new InvalidDataException("128K debe mostrar Ninguno sin perder la voz elegida.");
                    ContextChoice.SelectedIndex = 0;
                    if (VoiceChoice.SelectedItem is not ReplyVoice { Id: QwenVoice.Warm })
                        throw new InvalidDataException("96K debe recuperar la voz elegida.");
                    hardware = hardware with { InstalledRamGiB = 64, RamGiB = 63.2 };
                    ApplyHardwareProfile();
                    foreach (var context in new[] { BasaltProfile.Large, BasaltProfile.Maximum })
                    {
                        ContextChoice.SelectedIndex = Array.IndexOf(ContextOptions, context);
                        if (VisibleModels().Any(id => id == ModelId.Candidate || !BundledGlimmer && id == ModelId.Glimmer))
                            throw new InvalidDataException("Se ofreció un motor local fuera de 96K o 128K.");
                        if (settings.ContextTokens != context || VoiceChoice.IsEnabled || MemoryTest.Visibility != Visibility.Visible)
                            throw new InvalidDataException("Error al seleccionar contexto con 64 GB.");
                    }
                    hardware = hardware with { InstalledRamGiB = 32, RamGiB = 31.2 };
                    ApplyHardwareProfile();
                    if (settings.ContextTokens != 131072 || ContextChoice.Items.Count != 3)
                        throw new InvalidDataException("No se restauró 128K al volver a 32 GB.");
                    AdvancedModels.IsChecked = true;
                    if (VisibleModels().Contains(ModelId.Inkling)) throw new InvalidDataException("Se ofreció Inkling en una instalación nueva.");
                    settings.ImportedInklingModel = Path.Combine(paths.Root, "previo.gguf");
                    RefreshModelChoices();
                    if (!VisibleModels().Contains(ModelId.Inkling)) throw new InvalidDataException("Se ocultó una importación de Inkling.");
                    ModeChoice.SelectedValue = ModelId.Inkling;
                    AdvancedModels.IsChecked = false;
                    if (CurrentModel != ModelId.Inkling || ModeChoice.SelectedValue is not ModelId.Inkling)
                        throw new InvalidDataException("Se perdió el perfil previo de Inkling.");
                    AdvancedModels.IsChecked = true;
                    ModeChoice.SelectedValue = ModelId.Qwen;
                    settings.ImportedInklingModel = "";
                    AdvancedModels.IsChecked = false;
                    if (!VisibleModels().Contains(ModelId.Qwen) || VisibleModels().Contains(ModelId.Inkling) ||
                        ModeChoice.SelectedValue is not ModelId.Qwen) throw new InvalidDataException("Se perdió el respaldo activo.");
                    ContextChoice.SelectedIndex = 1;
                    if (settings.UseRecommendedEngine || settings.EngineMode != EngineMode.Qwen4 || VoiceChatButton.IsEnabled)
                        throw new InvalidDataException("El respaldo debe respetar la selección manual y bloquear la voz en 128K.");
                }
            }
            hardware = new([new(0, "NVIDIA GeForce RTX 4080", 16384, 15000, "fixture", "GPU-fixture")], 32) { AvailableRamMiB = 20000 };
            settings.EngineMode = EngineMode.Basalt;
            settings.UseRecommendedEngine = true;
            settings.Mode = AppMode.Visual;
            ApplyHardwareProfile(); RefreshControls();
            if (!VisibleModels().SequenceEqual([ModelId.Fast, ModelId.Swift, ModelId.Qwen]) || CurrentModel != ModelId.Fast ||
                settings.ContextTokens != 98304 || settings.ReasoningLevel != QwenReasoning.High || ReasoningChoice.IsEnabled ||
                !ContextOptions.SequenceEqual([98304]) || MemoryTest.Visibility == Visibility.Visible || runtime.Glimmer != null || runtime.Candidate != null ||
                AdvancedModels.Visibility != Visibility.Collapsed || WorkspaceChoice.IsEnabled || settings.Mode != AppMode.Programming ||
                ReleaseProfile.KvMemEngineFor(settings) != ReleaseProfile.Engine4080)
                throw new InvalidDataException("Perfil de RTX 4080 incorrecto.");
            ModeChoice.SelectedValue = ModelId.Qwen;
            ApplyHardwareProfile(); RefreshControls();
            if (CurrentModel != ModelId.Qwen || settings.ContextTokens != 98304 || PolyStrataProfile.Active(settings))
                throw new InvalidDataException("La RTX 4080 perdió Qwen4 con llama.cpp.");
            ModeChoice.SelectedValue = ModelId.Swift;
            if (settings.ContextTokens != 65536 || CurrentModel != ModelId.Swift)
                throw new InvalidDataException("No se recuperó Swift en RTX 4080.");
            ApplyHardwareProfile(); RefreshControls();
            if (CurrentModel != ModelId.Swift) throw new InvalidDataException("Se perdió Swift manual.");
            ModeChoice.SelectedValue = ModelId.Fast;
            if (!BasaltAda.Active(settings) || settings.ContextTokens != 98304 || settings.ReasoningLevel != QwenReasoning.High)
                throw new InvalidDataException("No se recuperó Basalt-RTX40.");
            hardware = new([new(0, "NVIDIA GeForce RTX 4080 Laptop GPU", 16384, 16384, "fixture")], 32);
            RefreshControls();
            if (VisibleModels().Length != 0 || ModeChoice.IsEnabled || StartButton.IsEnabled)
                throw new InvalidDataException("No se admite la versión Laptop.");
            ModelId[] VisibleModels() => ModeChoice.Items.Cast<ModelOption>().Select(m => m.Id).ToArray();
            AppPaths.AtomicWrite(report, "{\"status\":\"PASS\",\"profiles\":4,\"excludedLaptop\":true,\"gpuStarted\":false}");
        }
        catch (Exception error) { AppPaths.AtomicWrite(report, System.Text.Json.JsonSerializer.Serialize(new { status = "FAIL", error = error.ToString() })); }
    }
    private async Task InspectHardwareAsync()
    {
        try
        {
            hardware = await HardwareDetector.DetectAsync(CancellationToken.None);
            ApplyHardwareProfile();
            GpuLabel.Text = hardware.SelectedGpu?.Profile ?? hardware.Gpus.FirstOrDefault()?.Name ?? "No se detectó una placa NVIDIA";
            RamLabel.Text = $"{hardware.RamGiB:0.0} GiB de RAM · Windows {Environment.OSVersion.Version.Build}";
            StatusLabel.Text = hardware.Problem ?? (settings.Mode == AppMode.Visual ? visualPane.IsPrepared ? "Modelos listos. Pulsá Iniciar IA arriba a la derecha." : "Descargá los modelos para empezar a crear." : provisioner.IsPrepared(settings) ? "Todo listo para abrir el chat." : "Equipo compatible con el perfil. Prepará la IA para empezar.");
            DetailLabel.Text = hardware.Problem is null
                ? $"{hardware.SelectedGpu!.Profile} · contexto {settings.ContextTokens / 1024}K · {(hardware.SelectedGpu.IsRtx3090 ? "perfil pendiente de validación física" : "perfil de desarrollo") }"
                : "La descarga permanece deshabilitada en equipos fuera del alcance.";
            if (paths.SettingsRecoveryMessage is { } recovery) DetailLabel.Text = recovery;
        }
        catch (Exception ex) { StatusLabel.Text = ex.Message; GpuLabel.Text = "No se pudo comprobar la placa"; LogError(ex); }
        RefreshControls();
        await RefreshMemoryAsync();
    }
    private async Task RefreshMemoryAsync()
    {
        if (readingMemory || closing || exiting || memoryLifetime.IsCancellationRequested || hardware?.SelectedGpu is not { } gpu) return;
        readingMemory = true;
        try
        {
            var sample = await HardwareDetector.ReadMemoryAsync(gpu.Index, memoryLifetime.Token);
            if (closing) return;
            memoryUnavailable = false;
            var warning = runtime.State == RuntimeState.Ready && BasaltAda.WarnLowVram(settings, sample.FreeMiB);
            if (warning) VramUsage.Foreground = Brushes.Orange;
            else VramUsage.ClearValue(ForegroundProperty);
            VramUsage.Text = warning ? $"{LowVramNotice} ({sample.FreeMiB:N0} MiB)" : $"En uso: {sample.UsedMiB / 1024d:0.0} GiB · Libre: {sample.FreeMiB / 1024d:0.0} GiB";
            VramBar.Value = sample.UsedPercent; VramBar.Visibility = Visibility.Visible;
            AdjustAssistantMemory(gpu.Index, sample.FreeMiB);
            VramTotal.Text = $"Total: {sample.TotalMiB / 1024d:0.0} GiB · incluye todas las aplicaciones";
            if (hardware is not null)
            {
                var ram = HardwareDetector.RamSample();
                hardware = hardware with
                {
                    AvailableRamMiB = ram.Free,
                    Gpus = hardware.Gpus.Select(item => item.Index == gpu.Index ? item with { FreeMiB = sample.FreeMiB, TotalMiB = sample.TotalMiB } : item).ToArray()
                };
                RamLabel.Text = $"RAM: {ram.Free / 1024d:0.0} GiB libres de {hardware.RamGiB:0.0} GiB";
                if (!busy && !ContextChoice.IsDropDownOpen && settings.Mode == AppMode.Programming
                    && runtime.State is RuntimeState.Stopped or RuntimeState.Error
                    && GpuProfiles.AdjustContext(settings, hardware))
                {
                    PopulateContextChoices();
                    UpdateVoiceUiState();
                    UpdateContextDetail();
                    UpdateConfigurationSummary();
                }
            }
            RefreshControls();
        }
        catch (OperationCanceledException) when (closing || memoryLifetime.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException)
        {
            if (closing) return;
            memoryUnavailable = true;
            RefreshControls();
            ContextAvailability.Text = "Esperando medición de memoria…";
            VramUsage.ClearValue(ForegroundProperty);
            VramUsage.Text = "Medición de VRAM no disponible";
            VramBar.Visibility = Visibility.Collapsed;
            VramTotal.Text = "Se volverá a intentar automáticamente.";
        }
        finally { readingMemory = false; }
    }
    private bool? preparationReady;

    private void UpdatePreparationSection(bool ready)
    {
        // Las mediciones periódicas no deben deshacer un cambio manual.
        if (preparationReady == ready) return;
        preparationReady = ready;
        PreparationSection.IsExpanded = !ready;
    }

    private string? ChatMemoryProblem(int context, HardwareReport report)
    {
        var problem = GpuProfiles.MemoryProblem(settings.EngineMode, context, report);
        if (runtime.Glimmer == null || report.SelectedGpu is not { } gpu || report.Problem != null) return problem;
        return GpuProfiles.StartRamProblem(settings.EngineMode, context, report.AvailableRamMiB)
            ?? (gpu.FreeMiB < GlimmerProfile.MinimumFreeMiB ? $"Glimmer requiere {GlimmerProfile.MinimumFreeMiB:N0} MiB de VRAM libres." : null);
    }
    private void RefreshControls()
    {
        if (AmdEdition.Enabled)
        {
            UpdateButton.IsEnabled = UpdateBadge.IsEnabled = !busy && !closing;
            RefreshGromi();
            return;
        }
#if FORJA_DEVELOPMENT
        SelectLocalDefault();
#endif
        var compatible = hardware?.Problem is null && hardware?.SelectedGpu is not null && Environment.OSVersion.Version.Build >= 22000;
        var available = !busy && !closing;
        var memoryProblem = compatible && settings.Mode == AppMode.Programming && runtime.State != RuntimeState.Ready
            ? memoryUnavailable ? "Esperando medición de VRAM…" : ChatMemoryProblem(settings.ContextTokens, hardware!) : null;
        if (compatible && settings.Mode == AppMode.Programming && runtime.State is RuntimeState.Stopped or RuntimeState.Error)
        {
            var options = ContextOptions.Where(tokens => ChatMemoryProblem(tokens, hardware!) == null);
            var choices = string.Join(" · ", options.Select(tokens => $"{tokens / 1024}K"));
            ContextAvailability.Text = (choices.Length == 0 ? "Sin memoria suficiente para iniciar." : "Disponibles ahora: " + choices)
                + (memoryProblem == null ? "" : $"\n{settings.ContextTokens / 1024}K · {memoryProblem}");
        }
        else ContextAvailability.Text = "";
        var prepared = provisioner.IsPrepared(settings);
        if (!preparing) UpdatePreparationSection(prepared && settings.LicenseAccepted);
        var releaseIdle=memoryProblem!=null && !memoryUnavailable && CanReleaseIdle;
        StartButton.IsEnabled = available && compatible && (memoryProblem == null || releaseIdle) && prepared
            && (runtime.State == RuntimeState.Ready || settings.LicenseAccepted);
        var prerequisite = !compatible ? "No se detectó un equipo compatible." : !prepared ? "Prepará los modelos y herramientas de programación."
            : runtime.State != RuntimeState.Ready && !settings.LicenseAccepted ? "Revisá y aceptá las licencias antes de iniciar."
            : null;
        StartButton.ToolTip = prerequisite ?? (releaseIdle ? "Se suspenderán los motores inactivos y se volverá a comprobar la memoria. "+memoryProblem : memoryProblem);
        RefreshGromi();
        StartButton.Content = runtime.State == RuntimeState.Ready ? "Volver al chat" : "Iniciar IA";
        StopButton.IsEnabled = available && (runtime.State is not (RuntimeState.Stopped or RuntimeState.Error) || visualPane.IsActive);
        PrepareButton.IsEnabled = available && compatible && runtime.State != RuntimeState.Ready;
        var hasModelPartial = VerifiedDownloader.HasPartial(ReleaseProfile.ModelFor(settings), paths.ActiveModelPath(settings))
            || (settings.EngineMode == EngineMode.Qwen4 && VerifiedDownloader.HasPartial(QwenPlannerProfile.Embeddings,
                QwenPlannerProfile.ModelPath(paths, settings, QwenPlannerProfile.Embeddings)));
        PrepareButton.Content = preparationPaused || hasModelPartial ? "Reanudar preparación" : "Preparar IA";
        ChatNavigation.IsEnabled = ChatGroups.IsEnabled = available && (runtime.State == RuntimeState.Ready || runtime.Browsing);
        if (!runtime.ProcessesHealthy && !busy && ChatSidebar.Visibility != Visibility.Visible && recentChats.Length > 0)
        {
            recentChats = [];
            ChatGroups.Children.Clear();
            collapsedFolders.Clear();
            expandedHistories.Clear();
            ChatSearch.Clear();
        }
        EditInstructions.IsEnabled = available;
        PermissionChoice.IsEnabled = available && runtime.State is RuntimeState.Stopped or RuntimeState.Error;
        ContextChoice.IsEnabled = available && runtime.State is RuntimeState.Stopped or RuntimeState.Error;
        ReasoningPanel.Visibility = settings.Mode == AppMode.Programming && settings.EngineMode == EngineMode.Basalt
            ? Visibility.Visible : Visibility.Collapsed;
        ReasoningChoice.SelectedIndex = (int)settings.ReasoningLevel;
        ReasoningChoice.IsEnabled = available && !BasaltAda.Active(settings);
        ReasoningHint.Text = settings.ReasoningLevel == QwenReasoning.XHigh
            ? "Desde la próxima consulta, sin límite separado para pensar. Puede agotar la salida antes de responder."
            : "Se aplica a la próxima consulta sin reiniciar la IA. Un nivel más alto puede aumentar la espera.";
        MemoryTest.Visibility = settings.Mode != AppMode.Visual && settings.EngineMode == EngineMode.Basalt && !BasaltAda.Active(settings) ? Visibility.Visible : Visibility.Collapsed;
        MemoryTest.IsEnabled = ContextChoice.IsEnabled && StartButton.IsEnabled && !visualPane.IsActive;
        MemoryTest.ToolTip = MemoryTest.IsEnabled ? "Medir el contexto elegido con datos de prueba y una imagen." :
            StartButton.ToolTip ?? "Detené la IA antes de probar la memoria.";
        AdvancedButton.IsEnabled = ContextChoice.IsEnabled && settings.EngineMode is not (EngineMode.Inkling or EngineMode.Qwen4 or EngineMode.Basalt or EngineMode.Glimmer);
        GitHubButton.IsEnabled = ContextChoice.IsEnabled;
        RefreshModelChoices();
        ModeChoice.IsEnabled = AdvancedModels.IsEnabled = ContextChoice.IsEnabled && hardware?.SelectedGpu != null && lightChat == null && lightStart == null;
        ClassicChat.IsEnabled = VerifyChanges.IsEnabled = ContextChoice.IsEnabled && ReleaseProfile.AgentV2;
        StorageButton.IsEnabled = ContextChoice.IsEnabled;
        UpdateButton.IsEnabled = UpdateBadge.IsEnabled = available;
        ModelFolderButton.IsEnabled = ImportButton.IsEnabled = ContextChoice.IsEnabled;
        VerifyModelButton.IsEnabled = available && settings.Mode == AppMode.Programming && File.Exists(VerificationTarget().Path);
        ImportButton.IsEnabled &= settings.EngineMode != EngineMode.Qwen4;
        CancelButton.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        CancelButton.Content = preparing || visualPane.IsPreparing ? "Pausar" : "Cancelar";
        var visual = settings.Mode == AppMode.Visual;
        var bothStopped = runtime.State is RuntimeState.Stopped or RuntimeState.Error && !visualPane.IsActive;
        RefreshGlimmer(available && compatible && bothStopped && !visual);
        WorkspaceChoice.IsEnabled = available && hardware?.SelectedGpu?.IsRtx4080 != true;
        visualPane.SetAvailable(available, compatible);
        if (visual)
        {
            StartButton.IsEnabled = available && compatible && !visualPane.IsReady && visualPane.StartProblem.Length == 0;
            StartButton.ToolTip = visualPane.StartProblem is { Length: > 0 } reason ? reason : null;
            StartButton.Content = visualPane.IsReady ? "IA iniciada" : "Iniciar IA";
            StopButton.IsEnabled = available && (visualPane.IsActive || runtime.State is not (RuntimeState.Stopped or RuntimeState.Error));
            ContextChoice.IsEnabled = AdvancedButton.IsEnabled = GitHubButton.IsEnabled = false;
        }
        StartButton.Background = StartButton.IsEnabled ? Brushes.WhiteSmoke : new SolidColorBrush(Color.FromRgb(48, 49, 53));
        StartButton.Foreground = StartButton.IsEnabled ? Brushes.Black : Brushes.White;
        StopButton.Visibility = StopButton.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
        BrowseChats.Visibility = CanBrowse && !ChatHost.IsVisible ? Visibility.Visible : Visibility.Collapsed;
        BrowseChats.IsEnabled = available;
        StartButton.Visibility = (ChatHeading.Visibility == Visibility.Visible && !runtime.Browsing) || (visual && visualPane.IsReady)
            ? Visibility.Collapsed : Visibility.Visible;
        StorageButton.IsEnabled = available && bothStopped && lightChat == null && lightStart == null;
        UpdateChatMemory(prerequisite, memoryProblem);
    }
    private async Task SmokeVisualModesAsync(string report)
    {
        try
        {
            if (RenderOptions.ProcessRenderMode != System.Windows.Interop.RenderMode.SoftwareOnly)
                throw new Exception("La interfaz no inició con el renderizado compatible.");
            hardware = new([new(0, "NVIDIA GeForce RTX 5080", 16384, 15000, "fixture")], 32);
            var context = settings.ContextTokens; var engine = settings.EngineMode;
            // El ScrollViewer oculto todavía no tiene un árbol visual al iniciar la ventana.
            static bool ContainsProjectSelector(DependencyObject sidebar, DependencyObject? item)
            {
                for (; item != null; item = LogicalTreeHelper.GetParent(item))
                    if (ReferenceEquals(item, sidebar)) return true;
                return false;
            }
            if (!ContainsProjectSelector(ChatSidebar, OpenChatProject) || ChatSidebar.Visibility != Visibility.Collapsed
                || ContainsProjectSelector(SettingsSidebar, OpenChatProject))
                throw new InvalidDataException("El selector de proyecto debe estar únicamente en la barra del chat.");
            void CheckTitleButton(System.Windows.Controls.Button button)
            {
                UpdateLayout();
                var gap = MinimizeButton.TranslatePoint(new Point(), DeskBar).X -
                    button.TranslatePoint(new Point(button.ActualWidth, 0), DeskBar).X;
                if (!button.IsVisible || button.ActualWidth < 90 || gap < 0 || gap > 10 ||
                    !System.Windows.Shell.WindowChrome.GetIsHitTestVisibleInChrome(button))
                    throw new InvalidDataException("El control de IA debe estar activo junto a minimizar.");
            }
            CheckTitleButton(StartButton);
            SetChatLayout(true);
            ChatHost.Visibility = Visibility.Visible;
            var originalHardware = hardware;
            var minimum = GpuProfiles.MinimumFreeMiB(settings, hardware.SelectedGpu!);
            var requiredRam = GpuProfiles.MinimumRamMiB(settings.EngineMode, settings.ContextTokens);
            void CheckMemory(long free, long ram, string vramText, string ramText)
            {
                hardware = originalHardware with
                {
                    Gpus = [originalHardware.SelectedGpu! with { FreeMiB = free }],
                    AvailableRamMiB = ram
                };
                UpdateChatMemory(null, GpuProfiles.MemoryProblem(settings.EngineMode, settings.ContextTokens, hardware));
                UpdateLayout();
                if (!ChatMemory.IsVisible || !ChatMemoryDetail.Text.Contains(ramText) || !ChatVram.Text.Contains(vramText) ||
                    (ChatVram.Foreground == Brushes.Orange) != (free < minimum) ||
                    (ChatMemoryDetail.Foreground == Brushes.Orange) != (ram < requiredRam) ||
                    !ChatVram.Text.Contains(free.ToString("N0")) || ChatMemory.ActualWidth <= 0)
                    throw new InvalidDataException("Indicador del chat incorrecto: " + ChatMemoryDetail.Text);
            }
            var originalWidth = Width;
            Width = MinWidth;
            CheckMemory(minimum - 80, requiredRam, "faltan 80 MiB para iniciar", "RAM ·");
            CheckGromiPanel();
            Width = originalWidth;
            CheckMemory(minimum, requiredRam - 1003, "VRAM ·", $"faltan {1003:N0} MiB para iniciar");
            CheckMemory(minimum - 50, requiredRam - 1, "faltan 50 MiB para iniciar", "falta 1 MiB para iniciar");
            CheckMemory(minimum, requiredRam, "VRAM ·", "Mínimo para iniciar");
            hardware = originalHardware;
            StopButton.IsEnabled = true;
            StopButton.Visibility = Visibility.Visible;
            CheckTitleButton(StopButton);
            if (StartButton.IsVisible) throw new InvalidDataException("Inicio duplicado en el chat.");
            StopButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if (busy && operationFinished != null) await operationFinished.Task.WaitAsync(TimeSpan.FromSeconds(10));
            UpdateLayout();
            CheckTitleButton(StartButton);
            if (!IsVisible || StopButton.IsVisible || !StatusLabel.Text.StartsWith("IA detenida", StringComparison.Ordinal))
                throw new InvalidDataException("Detener IA debe volver al inicio sin cerrar Forja.");
            UpdatePreparationSection(true);
            UpdateLayout();
            if (PreparationSection.IsExpanded || PrepareButton.IsVisible || !ContextChoice.IsVisible || !StartButton.IsVisible)
                throw new InvalidDataException("Solo debe plegarse la preparación local.");
            PreparationSection.IsExpanded = true;
            UpdatePreparationSection(true);
            if (!PreparationSection.IsExpanded) throw new InvalidDataException("Se perdió la apertura manual.");
            PreparationSection.IsExpanded = false;
            UpdatePreparationSection(false);
            UpdateLayout();
            if (!PrepareButton.IsVisible) throw new InvalidDataException("La preparación pendiente debe quedar abierta.");
            foreach (var (index, control) in new (int, FrameworkElement)[] {
                (1, PermissionChoice), (2, VoiceChoice), (3, ImportButton), (0, ContextChoice) })
            {
                PreferencesSection.SelectedIndex = index;
                UpdateLayout();
                if (!control.IsVisible || !StartButton.IsVisible || !DeskBar.IsVisible || !DeskSurface.IsVisible)
                    throw new InvalidDataException($"Panel de configuración inaccesible: {index}.");
            }
            WorkspaceChoice.SelectedIndex = 1; RefreshControls();
            if (settings.Mode != AppMode.Visual || VisualContainer.Visibility != Visibility.Visible || WelcomePane.Visibility == Visibility.Visible || ProgrammingOptions.Visibility != Visibility.Collapsed
                || GitHubButton.Visibility != Visibility.Collapsed || StartButton.Visibility != Visibility.Visible || visualPane.StartProblem.Length == 0 || !ConfigurationSummary.Text.Contains(settings.Visual.Fibo(hardware?.SelectedGpu) ? "Fibo" : "HiDream")) throw new Exception("No se aisló el espacio visual con inicio visible y una explicación de lo que falta.");
            if (StartButton.IsEnabled || ((SolidColorBrush)StartButton.Background).Color != Color.FromRgb(48, 49, 53)) throw new Exception("Iniciar IA se destaca o habilita con modelos pendientes.");
            busy = true; RefreshControls();
            if (CancelButton.Visibility != Visibility.Visible || WelcomePane.IsAncestorOf(CancelButton) || !Equals(CancelButton.Content, "Cancelar")) throw new Exception("La cancelación no es accesible desde el encabezado visual.");
            busy = false; RefreshControls();
            visualPane.VerifyInterfaceForTests();
            WorkspaceChoice.SelectedIndex = 0; RefreshControls();
            if (settings.Mode != AppMode.Programming || VisualContainer.Visibility == Visibility.Visible || WelcomePane.Visibility != Visibility.Visible || settings.ContextTokens != context || settings.EngineMode != engine) throw new Exception("Se alteró programación al volver del modo visual.");
            settings.Mode = AppMode.Visual; paths.SaveSettings(settings);
            if (paths.LoadSettings().Mode != AppMode.Visual || File.Exists(paths.AgentExe) || File.Exists(paths.ComfyPython)) throw new Exception("Se requiere instalar un motor para seleccionar modo.");
            AppPaths.AtomicWrite(report, "{\"status\":\"PASS\",\"independentModes\":true,\"referenceEditing\":true,\"softwareRendering\":true,\"gpuStarted\":false}");
        }
        catch (Exception error) { AppPaths.AtomicWrite(report, System.Text.Json.JsonSerializer.Serialize(new { status = "FAIL", error = error.ToString() })); }
    }
    private void ApplyWorkspaceToUi()
    {
        var visual = settings.Mode == AppMode.Visual;
        switchingWorkspace = true; WorkspaceChoice.SelectedIndex = visual ? 1 : 0; switchingWorkspace = false;
        ProgrammingOptions.Visibility = visual ? Visibility.Collapsed : Visibility.Visible;
        ConfigurationExpander.IsExpanded = false;
        GitHubButton.Visibility = AdvancedButton.Visibility = visual ? Visibility.Collapsed : Visibility.Visible;
        WelcomePane.Visibility = !visual && ChatHost.Visibility != Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
        if (visual) SetChatVisible(false);
        VisualContainer.Visibility = visual ? Visibility.Visible : Visibility.Collapsed;
        StartButton.Visibility = Visibility.Visible;
        WorkspaceTitle.Text = visual ? "Imágenes y animación" : "Programación";
        WorkspaceDescription.Text = visual ? "Imágenes, cambios y animaciones, con la IA en tu PC." : "Chat, archivos y herramientas locales";
        DetailLabel.Text = visual ? "Creá imágenes, editá detalles o animá una imagen. Todo se procesa en tu equipo." : "Elegí el modelo y el contexto antes de iniciar.";
        visualPane.ReloadSettings(); UpdateConfigurationSummary();
    }
    private async void WorkspaceChoice_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (settings is null || visualPane is null || switchingWorkspace || WorkspaceChoice.SelectedIndex < 0) return;
        var requested = WorkspaceChoice.SelectedIndex == 1 ? AppMode.Visual : AppMode.Programming;
        if (requested == settings.Mode) return;
        if (busy || closing || hardware?.SelectedGpu?.IsRtx4080 == true) { ApplyWorkspaceToUi(); return; }
        if (runtime.State == RuntimeState.Ready || visualPane.IsActive)
        {
            if (MessageBox.Show(this, "Para cambiar de modo se detendrá la IA actual y se liberará su memoria. Tus archivos y resultados se conservan. ¿Continuar?", "Cambiar de modo", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            { ApplyWorkspaceToUi(); return; }
            await RunOperationAsync(async _ => { await runtime.StopAsync(); await visualPane.StopAsync(); });
            if (runtime.State == RuntimeState.Ready || visualPane.IsActive) { ApplyWorkspaceToUi(); return; }
        }
        settings.Mode = requested; paths.SaveSettings(settings); ApplyWorkspaceToUi(); RefreshControls();
        StatusLabel.Text = requested == AppMode.Visual ? "Modo visual seleccionado. Prepará sus modelos y pulsá Iniciar IA." : "Modo programación seleccionado. Elegí tu proyecto e iniciá la IA.";
    }
    private void ReasoningChoice_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (settings?.EngineMode != EngineMode.Basalt || ReasoningChoice.SelectedIndex < 0) return;
        try { SetReasoning((QwenReasoning)ReasoningChoice.SelectedIndex); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, "Forja 50", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SetReasoning(QwenReasoning level)
    {
        var previous = settings.ReasoningLevel;
        if (previous == level) return;
        settings.ReasoningLevel = level;
        try { paths.SaveSettings(settings); }
        catch
        {
            settings.ReasoningLevel = previous;
            ReasoningChoice.SelectedIndex = (int)previous;
            throw;
        }
        runtime.CancelPreload();
        RefreshControls();
        if (OwnChat && CurrentSession() is { } sid)
            Chat.CoreWebView2?.PostWebMessageAsJson(System.Text.Json.JsonSerializer.Serialize(
                new { sid, type = "reasoning", level = (int)level }));
    }

    private void ContextChoice_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (settings is null || paths is null || populatingContext) return; // XAML may raise this during InitializeComponent.
        var options = ContextOptions;
        var index = ContextChoice.SelectedIndex;
        if (index == options.Length && GpuProfiles.SupportsAutomaticContext(settings))
        {
            settings.AutomaticContext = true;
            if (hardware != null) GpuProfiles.AdjustContext(settings, hardware);
            PopulateContextChoices();
            UpdateVoiceUiState();
            paths.SaveSettings(settings);
            UpdateContextDetail();
            UpdateConfigurationSummary();
            RefreshControls();
            return;
        }
        if (index < 0 || index >= options.Length) return;
        var requestedContext = options[index];
        EngineTuning? recommended = null;
        try
        {
            if (settings.EngineMode == EngineMode.Basalt) BasaltProfile.Validate(requestedContext);
            else if (settings.EngineMode == EngineMode.Glimmer) QwenPlannerProfile.Validate(requestedContext);
            else if (settings.EngineMode == EngineMode.Qwen4) QwenPlannerProfile.Validate(requestedContext);
            else if (settings.EngineMode == EngineMode.Inkling) InklingProfile.Validate(requestedContext);
            else
            {
                if (hardware?.SelectedGpu is { } gpu)
                {
                    var preset = GpuProfiles.For(gpu);
                    if (settings.UseRecommendedProfile || gpu.IsRtx3090 && preset.MatchesTuning(settings.ContextTokens, settings.Tuning)) recommended = preset.CreateTuning(requestedContext);
                }
                (recommended ?? settings.Tuning).Validate(requestedContext);
            }
        }
        catch (InvalidDataException ex)
        {
            PopulateContextChoices();
            DetailLabel.Text = ex.Message + " Revisá Configuración avanzada antes de cambiar de contexto.";
            return;
        }
        settings.ContextTokens = requestedContext;
        if (GpuProfiles.SupportsAutomaticContext(settings)) settings.AutomaticContext = false;
        UpdateVoiceUiState();
        if (recommended is not null) settings.Tuning = recommended;
        if (!synchronizingProfile && settings.EngineMode == EngineMode.KvMem) settings.UseRecommendedProfile = false;
        paths.SaveSettings(settings);
        UpdateContextDetail();
        UpdateConfigurationSummary();
        RefreshControls();
    }
    private int[] ContextOptions => settings.EngineMode switch
    {
        EngineMode.Glimmer => QwenPlannerProfile.Contexts,
        EngineMode.Basalt when runtime?.Glimmer != null => QwenPlannerProfile.Contexts,
        EngineMode.Basalt => BasaltProfile.Contexts(hardware),
        EngineMode.Qwen4 => QwenPlannerProfile.Contexts,
        EngineMode.Inkling => InklingProfile.Contexts,
        _ => GpuProfiles.KvMemContexts(settings)
    };
    private string ContextLabel(EngineMode mode, int tokens) => tokens switch
    {
        BasaltProfile.Large when mode == EngineMode.Basalt => "192K · Basalt · 64 GB · prueba inicial",
        BasaltProfile.Maximum when mode == EngineMode.Basalt => "256K · Basalt · 64 GB · experimental",
        _ when mode == EngineMode.Glimmer || mode == EngineMode.Basalt && runtime?.Glimmer != null => tokens == QwenPlannerProfile.Context
            ? "96K · Glimmer · Menor consumo" : "128K · Glimmer · Recomendado",
        _ when mode == EngineMode.Basalt => $"{tokens / 1024}K · Basalt",
        _ when mode == EngineMode.Qwen4 && GpuProfiles.Is3090(settings) => $"{tokens / 1024}K · Qwen4 · RTX 3090",
        _ when mode == EngineMode.Qwen4 => $"{tokens / 1024}K · Qwen4{(tokens == QwenPlannerProfile.Context ? "" : " · experimental")}",
        InklingProfile.ExperimentalContext when mode == EngineMode.Inkling => "96K · Inkling 2 Mini · experimental",
        InklingProfile.MaxExperimentalContext when mode == EngineMode.Inkling => "128K · Inkling 2 Mini · experimental",
        131072 => "128K · RTX 3090 · inicial, validación física pendiente",
        65536 when mode == EngineMode.Inkling => "64K · Inkling 2 Mini",
        65536 when GpuProfiles.Is4080(settings) => "64K · RTX 4080 · Swift",
        65536 => GpuProfiles.Is3090(settings) ? "64K · RTX 3090 · menor uso de memoria" : "64K · experimental, pruebas básicas en 5080",
        _ => "32K · perfil de referencia"
    };
    private void PopulateContextChoices()
    {
        var guard = populatingContext; populatingContext = true;
        try
        {
            ContextChoice.Items.Clear();
            var options = ContextOptions;
            foreach (var tokens in options) ContextChoice.Items.Add(ContextLabel(settings.EngineMode, tokens));
            var index = Array.IndexOf(options, settings.ContextTokens);
            if (GpuProfiles.SupportsAutomaticContext(settings))
            {
                ContextChoice.Items.Add(settings.AutomaticContext
                    ? $"Automático · {settings.ContextTokens / 1024}K" : "Automático · 96K o 128K");
                if (settings.AutomaticContext) index = options.Length;
            }
            ContextChoice.SelectedIndex = index >= 0 ? index : 0;
        }
        finally { populatingContext = guard; }
    }
    private void ApplyModeToUi()
    {
        var basalt = settings.EngineMode is EngineMode.Basalt or EngineMode.Glimmer;
        var qwen4 = settings.EngineMode == EngineMode.Qwen4;
        var inkling = settings.EngineMode == EngineMode.Inkling;
        var guard = populatingMode; populatingMode = true;
        try
        {
            VerifyChanges.IsChecked = settings.VerifyChanges;
            ClassicChat.IsChecked = settings.ClassicChat;
            RefreshModelChoices();
            ModeHint.Text = basalt && settings.UseUncensored ? "Variante comunitaria con menos rechazos. Descarga independiente de 34,4 GB. Conserva los permisos de OpenCode." : basalt ? "Qwen4 con visión dinámica. Podés adjuntar capturas, imágenes y PDF al chat."
                : qwen4 ? "Qwen4 planifica y ejecuta en el mismo chat de OpenCode."
                : inkling ? "Inkling 2 Mini para planificar y ejecutar en OpenCode."
                : GpuProfiles.Is3090(settings) ? "RTX 3090: motor KVMem para RTX 30 y Qwen Swift. Perfil inicial 128K para aprovechar los 24 GB; validación física pendiente." : $"KVMem {ReleaseProfile.KvMemVersion} con Qwen Swift, contexto 32K o 64K y caché KV en RAM. Validación física pendiente.";
            DownloadNote.Text = basalt ? "Basalt usa un archivo de 34,4 GB. Guardalo en un SSD."
                : qwen4 ? "Qwen4 y su tabla Q8 ocupan juntos 37,3 GB. Guardalos en un SSD."
                : inkling ? "Inkling y su borrador DSpark ocupan juntos 11,93 GB. Podés elegir un SSD para guardarlos."
                : "El modelo pesa unos 12,8 GB. Elegí dónde guardarlo: la descarga se puede reanudar y se verifica antes de usarla.";
            ContextHint.Text = basalt ? (ContextOptions.Length > 2
                ? "64 GB o más detectados. Probá primero 192K y después 256K. Desde 192K se usa RAM para ampliar la caché. Objetivo de VRAM libre: 500 MiB."
                : "128K inicial o 96K. Para 192K y 256K se necesitan 64 GB de RAM.")
                : PolyStrataProfile.Active(settings) ? "128K inicial o 96K con menor consumo. KVMem selecciona el historial y reserva 512 MiB de VRAM."
                : qwen4 ? "96K recomendado. 128K experimental. Forja comprueba la reserva de 512 MiB al iniciar."
                : inkling ? "64K recomendado con caché Q8/Q8. Los perfiles experimentales de 96K y 128K usan Q8/Q4 y requieren la GPU casi libre."
                : GpuProfiles.Is3090(settings) ? "128K inicial: 96K de historial seleccionado y 16K de reserva en GPU, con hasta 8 GiB de caché en RAM. KVMem recupera historial: no equivale a atención completa sobre 128K en GPU. Podés elegir 64K o 32K con la IA detenida." : "64K permite un historial más largo mediante KVMem y reserva hasta 4 GiB de caché en RAM. No equivale a atender 64K completos en GPU. Cambialo con la IA detenida.";
            if (basalt && runtime?.Glimmer != null)
            {
                if (settings.EngineMode == EngineMode.Glimmer)
                    DownloadNote.Text = "Glimmer 1.5 ocupa 16,74 GB. Elegí un SSD o importá el archivo .muse verificado.";
                ModeHint.Text = "Glimmer 1.5 en alto admite código e imágenes. Para PDF elegí Qwen4.";
                ContextHint.Text = "128K recomendado. Elegí 96K para dejar más VRAM libre.";
            }
            if (BasaltAda.Active(settings))
            {
                ModeHint.Text = "Basalt-RTX40 0.3.21 · Alto · Usá Swift si el paquete no está disponible.";
                ContextHint.Text = "96K · Si queda menos de 1 GiB de VRAM libre, Forja muestra un aviso.";
            }
            ModelLocation.Text = runtime?.Glimmer?.Pack ?? (string.IsNullOrWhiteSpace(paths.ImportedModelPath(settings)) ? paths.ModelDirectoryPath(settings) : paths.ActiveModelPath(settings));
            ModeFootnote.Text = settings.EngineMode == EngineMode.Glimmer ? "RTX 5080 probada. Validación física en RTX 5070 Ti pendiente."
                : GpuProfiles.Is4080(settings) ? "RTX 4080 · Solo programación · Perfil experimental pendiente de validación física."
                : PolyStrataProfile.Active(settings) ? "RTX 3090 · KVMem sm86 · pendiente de validación física."
                : basalt ? "RTX 5080 probada hasta 128K. 192K, 256K y RTX 5070 Ti pendientes de validación física."
                : qwen4 || inkling ? "Perfil probado en RTX 5080. Validación física en RTX 5070 Ti pendiente."
                : "La variante Swift tiene condiciones propias para uso comercial. Visión desactivada para reservar memoria al código. La 5070 Ti y la 3090 todavía requieren validación física en Forja.";
            PopulateContextChoices();
        }
        finally { populatingMode = guard; }
        UpdateVoiceUiState();
        UpdateConfigurationSummary();
    }
    private void UpdateContextDetail()
    {
        if (runtime?.Glimmer != null)
        {
            DetailLabel.Text = $"Glimmer · Alto · {settings.ContextTokens / 1024}K · {GlimmerProfile.MinimumFreeMiB:N0} MiB libres para iniciar.";
            return;
        }
        if (settings.EngineMode == EngineMode.Basalt)
        {
            DetailLabel.Text = $"Basalt · {settings.ContextTokens / 1024}K · {BasaltProfile.MinimumFreeFor(settings.ContextTokens):N0} MiB libres para iniciar.";
            return;
        }
        if (settings.EngineMode == EngineMode.Qwen4)
        {
            DetailLabel.Text = $"Qwen4 · {settings.ContextTokens / 1024}K · {GpuProfiles.MinimumQwenMiB(settings):N0} MiB libres para iniciar.";
            return;
        }
        if (settings.EngineMode == EngineMode.Inkling)
        {
            var minimumFree = InklingProfile.MinimumFreeFor(settings.ContextTokens);
            DetailLabel.Text = settings.ContextTokens != InklingProfile.Context
                ? $"Inkling · {settings.ContextTokens / 1024}K experimental · {minimumFree:N0} MiB libres para iniciar. Validación en RTX 5070 Ti pendiente."
                : $"Inkling · 64K · {minimumFree:N0} MiB libres para iniciar.";
            return;
        }
        DetailLabel.Text = GpuProfiles.Is4080(settings) ? $"RTX 4080 · {settings.ContextTokens / 1024}K · KVMem sm89 · experimental"
            : GpuProfiles.Is3090(settings) ? $"RTX 3090 · {settings.ContextTokens / 1024}K · motor sm86 · perfil inicial pendiente de validación física."
            : (settings.ContextTokens == 65536 ? "64K: pruebas básicas aprobadas en RTX 5080; uso prolongado y 5070 Ti pendientes de validar." : "32K: perfil de referencia. El historial se resume cuando se acerca al límite.");
    }
    private void ModeChoice_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (settings is null || paths is null || populatingMode) return;
        if (ModeChoice.SelectedItem is not ModelOption choice) return;
        if (busy || closing || runtime.State is not (RuntimeState.Stopped or RuntimeState.Error) ||
            !ModeChoice.IsEnabled || !ModelOptions().Contains(choice)) { ApplyModeToUi(); return; }
        var wasBasalt = settings.EngineMode == EngineMode.Basalt;
        var sameBaseProfile = !BundledGlimmer && wasBasalt && !settings.UseUncensored && choice.Id is ModelId.Fast or ModelId.Glimmer or ModelId.Candidate;
#if FORJA_DEVELOPMENT
        preferGlimmer = choice.Id == ModelId.Glimmer;
        runtime.Glimmer = preferGlimmer ? OptimizedGlimmer : null;
        runtime.Candidate = choice.Id == ModelId.Candidate ? OptimizedBasalt : null;
#endif
        if (sameBaseProfile)
        {
            ApplyModeToUi(); RefreshControls(); UpdateContextDetail();
            return;
        }
        settings.UseUncensored = choice.Id == ModelId.Uncensored;
        settings.EngineMode = choice.Id switch
        {
            ModelId.Glimmer when BundledGlimmer => EngineMode.Glimmer,
            ModelId.Qwen => EngineMode.Qwen4,
            ModelId.Inkling => EngineMode.Inkling,
            ModelId.Swift => EngineMode.KvMem,
            _ => EngineMode.Basalt
        };
        SyncInstalledGlimmer();
        settings.UseRecommendedEngine = GpuProfiles.Is4080(settings) ? settings.EngineMode == EngineMode.Basalt
            : settings.EngineMode == EngineMode.Glimmer || (!BundledGlimmer && settings.EngineMode == EngineMode.Basalt)
                || (GpuProfiles.Is3090(settings) && settings.EngineMode == EngineMode.Qwen4);
        settings.LicenseAccepted = false; LicenseCheck.IsChecked = false;
        if (settings.EngineMode == EngineMode.Glimmer)
        {
            if (!wasBasalt || BasaltProfile.Expanded(settings.ContextTokens)) settings.ContextTokens = QwenPlannerProfile.ExtendedContext;
        }
        else if (settings.EngineMode == EngineMode.Basalt)
        {
            if (BasaltAda.Active(settings))
            {
                settings.ContextTokens = QwenPlannerProfile.Context;
                settings.ReasoningLevel = QwenReasoning.High;
            }
            else if (!wasBasalt) settings.ContextTokens = QwenPlannerProfile.ExtendedContext;
        }
        else if (settings.EngineMode == EngineMode.Qwen4) settings.ContextTokens = GpuProfiles.Is3090(settings) ? QwenPlannerProfile.ExtendedContext : QwenPlannerProfile.Context;
        else if (settings.EngineMode == EngineMode.Inkling) settings.ContextTokens = InklingProfile.Context;
        else if (!GpuProfiles.KvMemContexts(settings).Contains(settings.ContextTokens)) settings.ContextTokens = ReleaseProfile.Context;
        if (hardware != null) GpuProfiles.AdjustContext(settings, hardware);
        paths.SaveSettings(settings);
        ApplyModeToUi(); RefreshControls(); UpdateContextDetail();
        StatusLabel.Text = "Perfil seleccionado. Pulsá Preparar IA para descargar los componentes que falten.";
    }
    private void GitHub_Click(object sender, RoutedEventArgs e)
    {
        if (busy || closing || runtime.State is not (RuntimeState.Stopped or RuntimeState.Error)) return;
        new GitHubWindow(paths, settings, http) { Owner = this }.ShowDialog();
        RefreshControls();
    }
    private void Advanced_Click(object sender, RoutedEventArgs e)
    {
        if (busy || closing || runtime.State is not (RuntimeState.Stopped or RuntimeState.Error)) return;
        if (settings.EngineMode is EngineMode.Qwen4 or EngineMode.Basalt or EngineMode.Glimmer or EngineMode.Inkling) return;
         var dialog = new AdvancedSettingsWindow(settings) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        settings.Tuning = dialog.Result; settings.ContextTokens = dialog.ContextTokens;
        UpdateVoiceUiState();
        settings.UseRecommendedProfile = hardware?.SelectedGpu is { } gpu && GpuProfiles.For(gpu).Matches(settings.ContextTokens, settings.Tuning);
        synchronizingProfile = true;
        PopulateContextChoices();
        synchronizingProfile = false;
        paths.SaveSettings(settings); UpdateConfigurationSummary();
        StatusLabel.Text = "Configuración guardada. Se aplicará al iniciar la IA.";
    }
    private void UpdateConfigurationSummary()
    {
        if (settings is null || ConfigurationSummary is null) return;
        if (settings.Mode == AppMode.Visual && visualPane is not null) { ConfigurationSummary.Text = visualPane.Summary; return; }
        if (runtime?.Glimmer != null)
        {
            ConfigurationSummary.Text = $"Perfil: {hardware?.SelectedGpu?.Profile}\nGlimmer 1.5 · Alto · 15 borradores\nCaché de conversaciones e imágenes en RAM\nContexto: {settings.ContextTokens:N0} tokens\nVRAM libre al iniciar: {GlimmerProfile.MinimumFreeMiB:N0} MiB";
            return;
        }
        if (settings.EngineMode == EngineMode.Basalt)
        {
            var ada = BasaltAda.Active(settings);
            var version = ada ? "RTX40 0.3.21 · Alto" : runtime?.Candidate != null ? "0.12 · Experimental" : "0.10.0";
            var reserve = ada ? BasaltAda.ReserveMiB : BasaltProfile.ReserveFor(settings.ContextTokens, hardware?.SelectedGpu?.FreeMiB);
            ConfigurationSummary.Text = $"Perfil: {hardware?.SelectedGpu?.Profile}\n{ReleaseProfile.ModelFor(settings).Name}\nBasalt {version} · DFlash 2 × 8 · KV INT8\nVisión dinámica · RTX {(ada ? "4080" : "50")}\n"
                + $"Contexto: {settings.ContextTokens:N0} tokens\nVRAM libre al iniciar: {BasaltProfile.MinimumFreeFor(settings.ContextTokens):N0} MiB · reserva de {reserve:N0} MiB\nOpenCode {ReleaseProfile.AgentVersion} · 127.0.0.1";
            return;
        }
        if (settings.EngineMode == EngineMode.Qwen4)
        {
            if (PolyStrataProfile.Active(settings))
            {
                ConfigurationSummary.Text = $"Perfil: {hardware?.SelectedGpu?.Profile}\n{QwenPlannerProfile.ModelName}\nKVMem PolyStrata 0.20.poly2 · sm86\n"
                    + $"Contexto: {settings.ContextTokens:N0} tokens · MTP 3 · KV Q8\n"
                    + $"VRAM libre al iniciar: {GpuProfiles.MinimumQwenMiB(settings):N0} MiB · reserva de 512 MiB\nOpenCode {ReleaseProfile.AgentVersion} · 127.0.0.1";
                return;
            }
            ConfigurationSummary.Text = $"Perfil: {hardware?.SelectedGpu?.Profile ?? "por detectar"}\n{QwenPlannerProfile.ModelName}\nllama.cpp b13917 · MTP 2 · CUDA 13.5\n"
                + $"Contexto: {settings.ContextTokens:N0} tokens · 1 sesión\nFlash Attention · KV Q8/Q8\n"
                + $"VRAM libre al iniciar: {GpuProfiles.MinimumQwenMiB(settings):N0} MiB · reserva de 512 MiB\nOpenCode {ReleaseProfile.AgentVersion} · 127.0.0.1";
            return;
        }
        if (settings.EngineMode == EngineMode.Inkling)
        {
            ConfigurationSummary.Text = $"Perfil: {hardware?.SelectedGpu?.Profile ?? "por detectar"}\n{InklingProfile.ModelName}\nllama.cpp {InklingProfile.RuntimeVersion} · CUDA 13.5\n"
                + $"Contexto: {settings.ContextTokens:N0} tokens{(settings.ContextTokens != InklingProfile.Context ? " · experimental" : "")} · 1 sesión\n"
                + $"Flash Attention · KV {InklingProfile.KvType} para K y {InklingProfile.ValueCacheType(settings.ContextTokens)} para V\n"
                + $"DSpark Q8_0 · {InklingProfile.DraftTokens} borradores\nRazonamiento: {InklingProfile.ThinkingTokens:N0} tokens\n"
                + $"VRAM libre al iniciar: {InklingProfile.MinimumFreeFor(settings.ContextTokens):N0} MiB\nOpenCode {ReleaseProfile.AgentVersion} · 127.0.0.1";
            return;
        }
        var t = settings.Tuning;
         ConfigurationSummary.Text = $"Perfil: {hardware?.SelectedGpu?.Profile ?? "por detectar"}\nAjustes: {(settings.UseRecommendedProfile ? "automáticos" : "personalizados")}\nQwen 27B · Swift 1.5 · IQ3_S\nKVMem {ReleaseProfile.KvMemVersion}\nOpenCode {ReleaseProfile.AgentVersion}\nGit 2.56.1.2 · Node 24.24.0\nContexto: {settings.ContextTokens:N0} tokens\nHistorial GPU: {t.HistoryTokens:N0}\nReserva GPU: {t.GenerationReserve:N0}\nCaché RAM: {t.EffectiveHostMiB(settings.ContextTokens):N0} MiB\nKV: {t.KvType} · GDN: FP16\nInicio / reciente: {t.SinkTokens} / {t.RecentTokens}\nPrefill: {t.PrefillChunk} · MTP: {t.DraftTokens} borradores\nNgram: {t.NgramDraftTokens} · mínimo {t.NgramMinMatch}\nMTP adaptativo: desactivado\nVentana MTP: historial completo\nRazonamiento: {t.ThinkingTokens:N0} tokens\nSalida máxima: {t.MaxOutput:N0} tokens\nTemperatura motor / agente: {t.Temperature} / {t.AgentTemperature}\nTop P: {t.TopP} · Top K: {t.TopK}\nMin P: {t.MinP}\n1 sesión · 1 petición a la vez\nVisión / caché SSD: desactivadas\nPerfil automático: desactivado\nRed: solo 127.0.0.1\nHistorial: resumen automático";
    }
    private void ApplyHardwareProfile()
    {
        if (hardware?.SelectedGpu is not { } gpu) return;
        _ = GpuProfiles.Apply(settings, gpu, BundledGlimmer && !string.IsNullOrWhiteSpace(gpu.Uuid));
        SyncInstalledGlimmer();
        if (gpu.IsRtx4080 && settings.Mode != AppMode.Programming)
        {
            settings.Mode = AppMode.Programming;
            ApplyWorkspaceToUi();
        }
        if (runtime.State is RuntimeState.Stopped or RuntimeState.Error) GpuProfiles.AdjustContext(settings, hardware);
        if (settings.EngineMode == EngineMode.Basalt && !ContextOptions.Contains(settings.ContextTokens))
            settings.ContextTokens = QwenPlannerProfile.ExtendedContext;
        LicenseCheck.IsChecked = settings.LicenseAccepted;
        synchronizingProfile = true;
        ApplyModeToUi();
        synchronizingProfile = false;
        paths.SaveSettings(settings); UpdateConfigurationSummary();
    }
    private Task RunOperationAsync(Func<CancellationToken, Task> action) => RunOperationAsync(action, false);
    private async Task RunOperationAsync(Func<CancellationToken, Task> action, bool updating)
    {
        if (!preparing && !visualPane.IsPreparing) preparationPaused = false;
        if (busy || closing) return; busy = true; operation = new(); operationFinished = new(TaskCreationOptions.RunContinuationsAsynchronously); Progress.Visibility = Visibility.Visible; Progress.IsIndeterminate = true; RefreshControls();
        try
        {
            await action(operation.Token);
            if (!updating && settings.Mode == AppMode.Visual) DetailLabel.Text = visualPane.IsReady ? "La IA está lista para tu próxima creación." : "Podés iniciar la IA desde el botón de arriba a la derecha.";
        }
        catch (OperationCanceledException)
        {
            if (updating && !closing && !operation.IsCancellationRequested)
            {
                StatusLabel.Text = "Se agotó el tiempo de espera al consultar las actualizaciones. Volvé a intentarlo.";
                if (ChatHost.IsVisible) MessageBox.Show(this, StatusLabel.Text, "Actualizaciones de Forja", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            StatusLabel.Text = preparationPaused ? settings.Mode == AppMode.Visual ? "Descarga pausada. Abrí Modelos y descargas para continuar." : "Preparación pausada. Pulsá Preparar / reanudar para continuar." : settings.Mode == AppMode.Visual ? "Acción visual cancelada. Las creaciones anteriores se conservan." : "Acción cancelada. La descarga parcial se conserva para reanudar.";
            if (settings.Mode == AppMode.Visual) DetailLabel.Text = visualPane.IsReady ? "La IA sigue disponible para tu próximo pedido." : "Tus archivos se conservan. Podés volver a iniciar la IA cuando quieras.";
        }
        catch (Exception ex)
        {
            LogError(ex);
            StatusPanel.Visibility = Visibility.Visible;
            StatusLabel.Text = ex.Message;
            DetailLabel.Text = "Podés revisar Diagnóstico y reintentar. No se muestra un error de una operación anterior.";
            if (updating && !closing && ChatHost.IsVisible)
                MessageBox.Show(this, ex.Message, "Actualizaciones de Forja", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { operation.Dispose(); operation = null; busy = false; Progress.Visibility = Visibility.Collapsed; RefreshControls(); operationFinished.TrySetResult(); }
    }
    private void Storage_Click(object sender, RoutedEventArgs e)
    {
        if (busy || closing || lightChat != null || lightStart != null || visualPane.IsActive || runtime.State is not (RuntimeState.Stopped or RuntimeState.Error)) return;
        var window = new StorageWindow(paths, settings, releaseBrowser: ReleaseBrowserForCleanupAsync) { Owner = this };
        window.ShowDialog();
        if (window.DataDeleted) RefreshAfterStorageCleanup(window.SettingsDeleted);
        else { ApplyModeToUi(); RefreshControls(); }
    }
    private void RefreshAfterStorageCleanup(bool settingsDeleted)
    {
        preparationPaused = false;
        if (settingsDeleted)
        {
            settings = new(); LicenseCheck.IsChecked = false;
            ApplyHardwareProfile();
        }
        SetChatVisible(false); WelcomePane.Visibility = Visibility.Visible;
        PermissionChoice.SelectedIndex = (int)settings.Permissions;
        ApplyModeToUi(); ApplyWorkspaceToUi(); RefreshControls();
        StatusLabel.Text = "Limpieza completada. Forja sigue abierta; podés preparar la IA de nuevo.";
        DetailLabel.Text = settingsDeleted ? "Se restauraron los ajustes iniciales. Los archivos de tus proyectos se conservaron." : "Se eliminaron solo las categorías confirmadas.";
    }
    private async Task ReleaseBrowserForCleanupAsync()
    {
        if (!browserReady || Chat.CoreWebView2 is null) return;
        var environment = Chat.CoreWebView2.Environment;
        var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnExited(object? sender, CoreWebView2BrowserProcessExitedEventArgs args) => exited.TrySetResult();
        environment.BrowserProcessExited += OnExited;
        try { Chat.Dispose(); browserReady = false; await exited.Task.WaitAsync(TimeSpan.FromSeconds(15)); }
        finally
        {
            environment.BrowserProcessExited -= OnExited;
            if (Chat.Parent is System.Windows.Controls.Panel parent)
            {
                var index = parent.Children.IndexOf(Chat);
                parent.Children.Remove(Chat);
                UnregisterName("Chat");
                Chat = new Microsoft.Web.WebView2.Wpf.WebView2 { Name = "Chat", Visibility = Visibility.Collapsed };
                RegisterName("Chat", Chat); parent.Children.Insert(index, Chat);
            }
        }
    }
    private void SetChatVisible(bool visible)
    {
        if (visible)
        {
            dictation?.Cancel();
            DictationStatus.Text = "";
            UpdateVoiceUiState();
        }
        if (!visible)
        {
            StopVoiceChat();
            ReadReplies.IsChecked = false;
            Silence();
            dictation?.Cancel();
            DictationStatus.Text = "";
            DictationDraft.Clear();
            DictationDraft.Visibility = Visibility.Collapsed;
        }
        Chat.Visibility = ChatHost.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        SetChatLayout(visible);
    }

    private void Silence()
    {
        speechGeneration++;
        speech.Stop();
    }

    private void Silence_Click(object sender, RoutedEventArgs e)
    {
        if (conversation.Active) { EndConversation(); return; }
        StopVoiceChat();
        Silence();
        if (ChatHost.IsVisible) DictationStatus.Text = "";
    }

    private bool VoiceAllowed => settings.ContextTokens < QwenPlannerProfile.ExtendedContext;
    private bool syncingVoiceChoice;
    private const string VoiceLimit = "Voz desactivada desde 128K para reservar RAM. Detené la IA y elegí 96K para usar la voz.";

    private void UpdateVoiceUiState()
    {
        var allowed = VoiceAllowed;
        if (!allowed && VoiceChoice.IsEnabled)
        {
            StopVoiceChat();
            Silence();
        }
        VoiceChoice.IsEnabled = TestMicrophone.IsEnabled = allowed;
        // El límite de contexto cambia la selección visible, no la preferencia guardada.
        var visibleId = allowed ? settings.ReplyVoice : "none";
        if (VoiceChoice.SelectedItem is not ReplyVoice current || current.Id != visibleId)
        {
            syncingVoiceChoice = true;
            try { VoiceChoice.SelectedItem = VoiceChoice.Items.Cast<ReplyVoice>().FirstOrDefault(v => v.Id == visibleId); }
            finally { syncingVoiceChoice = false; }
        }
        if (dictation is null) DictateButton.IsEnabled = VoiceChatButton.IsEnabled = allowed;
        if (!allowed)
        {
            DictationStatus.Text = VoiceLimit;
            MicrophoneHint.Text = "Micrófono desactivado desde 128K";
        }
        else
        {
            if (DictationStatus.Text == VoiceLimit) DictationStatus.Text = "";
            if (MicrophoneHint.Text == "Micrófono desactivado desde 128K") MicrophoneHint.Text = "Whisper local · Micrófono apagado";
        }
        var hasVoice = allowed && VoiceChoice.SelectedItem is ReplyVoice { Id: not "none" };
        PreviewVoice.IsEnabled = hasVoice;
        ReadReplies.IsEnabled = hasVoice;
        if (!hasVoice) ReadReplies.IsChecked = false;
        VoiceHint.Text = VoiceStatus();
    }

    private void StopVoiceChat()
    {
        conversation.Stop();
        speech.Dispose();
        dictation?.Cancel();
        UpdateVoiceChatButton();
    }

    private void EndConversation()
    {
        StopVoiceChat();
        ReadReplies.IsChecked = false;
        Silence();
        DictationStatus.Text = "Charla detenida · Micrófono apagado";
    }

    private string? CurrentSession() => AgentConfiguration.SessionId(Chat.Source, runtime.AgentPort, settings.LastProject);

    private void UpdateVoiceChatButton()
    {
        VoiceChatButton.Background = conversation.Active ? ActiveTealBrush : IdleButtonBrush;
        VoiceChatLabel.Text = conversation.Active ? "Detener" : "Charlar";
        VoiceChatButton.ToolTip = conversation.Active
            ? "Detener charla por voz"
            : "Con una voz preparada, vuelve a escuchar después de cada respuesta. Pulsá Detener para terminar.";
    }

    private void ReadReplies_Changed(object sender, RoutedEventArgs e)
    {
        Silence();
        if (ReadReplies.IsChecked == true && !CanReadReplies())
        {
            DictationStatus.Text = VoiceStatus();
            ReadReplies.IsChecked = false;
            return;
        }
        spokenSession = AgentConfiguration.SessionId(Chat.Source, runtime.AgentPort, settings.LastProject);
        readFrom = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        replyTimer.IsEnabled = ReadReplies.IsChecked == true;
        if (ReadReplies.IsChecked != true && conversation.Active) StopVoiceChat();
    }

    private void VoiceChoice_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (syncingVoiceChoice || !VoiceAllowed) return;
        StopVoiceChat();
        Silence();
        ReadReplies.IsChecked = false;
        if (VoiceChoice.SelectedItem is not ReplyVoice voice) return;
        settings.ReplyVoice = voice.Id;
        UpdateVoiceUiState();
        if (!IsLoaded) return;
        try { paths.SaveSettings(settings); }
        catch (Exception ex) { VoiceHint.Text = ex.Message; }
    }

    private bool CanReadReplies() => VoiceAllowed &&
        VoiceChoice.SelectedItem is ReplyVoice { Id: not "none", Requirement: null };

    private string VoiceStatus() => !VoiceAllowed ? VoiceLimit : VoiceChoice.SelectedItem switch
    {
        ReplyVoice { Id: "none" } => "No se leerán las respuestas en voz alta.",
        ReplyVoice { Requirement: { } requirement } => requirement,
        ReplyVoice { Qwen: not null } => "Qwen3-TTS VoiceDesign · CPU · 6 hilos · Lectura progresiva sin conexión.",
        _ => "Síntesis local en CPU · Efecto electrónico moderado."
    };

    private async void PreviewVoice_Click(object sender, RoutedEventArgs e)
    {
        if (!VoiceAllowed || busy || closing || dictation is not null) return;
        Silence();
        if (VoiceChoice.SelectedItem is not ReplyVoice selected || selected.Id == "none") return;
        if (selected.Requirement is not null)
        {
            var description = selected.Qwen is { } profile
                ? $"las dos voces de Qwen3-TTS VoiceDesign con ONNX INT4 y Python aislado (aprox. {profile.DownloadMB} MB)"
                : $"JARVIS con Pocket TTS (aprox. {selected.Pocket!.DownloadMB} MB pendientes)";
            if (MessageBox.Show(this, $"¿Preparar {description}? Los archivos se guardan en {paths.Runtime}. La síntesis funciona en CPU.",
                "Preparar voz local", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            await RunOperationAsync(async ct =>
            {
                var progress = new Progress<PreparationProgress>(p =>
                {
                    if (closing || ct.IsCancellationRequested) return;
                    StatusLabel.Text = p.Stage;
                    DetailLabel.Text = p.TransferDetails;
                    Progress.IsIndeterminate = p.Percentage is null;
                    if (p.Percentage is { } percent) Progress.Value = percent;
                });
                if (selected.Qwen is { } qwen) await qwen.PrepareAsync(new VerifiedDownloader(http), progress, ct);
                else await provisioner.PreparePocketAsync(selected.Pocket!, progress, ct);
                StatusLabel.Text = "Voz preparada · " + selected.Label;
            });
            if (closing || selected.Requirement is not null || !ReferenceEquals(VoiceChoice.SelectedItem, selected)) return;
        }
        VoiceHint.Text = VoiceStatus();
        if (CanReadReplies()) _ = await SpeakAsync(selected.Qwen is null ? PocketVoice.PreviewText : QwenVoice.Preview);
    }

    private async Task<bool> SpeakAsync(string text)
    {
        if (!VoiceAllowed || VoiceChoice.SelectedItem is not ReplyVoice voice || voice.Id == "none") return false;
        var generation = speechGeneration;
        try
        {
            await speech.SpeakAsync(voice, text, conversation.Active);
            return generation == speechGeneration && !closing;
        }
        catch (OperationCanceledException) when (generation != speechGeneration || closing) { return false; }
        catch (Exception)
        {
            if (generation != speechGeneration || closing) return false;
            StopVoiceChat();
            ReadReplies.IsChecked = false;
            DictationStatus.Text = "No se pudo generar o reproducir la voz. Revisá la configuración de voz y la salida de audio.";
            if (!ChatHost.IsVisible) StatusLabel.Text = DictationStatus.Text;
            return false;
        }
    }

    private async void CheckReply(object? sender, EventArgs e)
    {
        if (closing || checkingReply || !replyTimer.IsEnabled) return;
        var session = CurrentSession();
        if (conversation.Waiting && !conversation.AcceptSession(session))
        {
            EndConversation();
            return;
        }
        if (session != spokenSession)
        {
            Silence();
            spokenSession = session;
        }
        if (session is null || dictation is not null || runtime.State != RuntimeState.Ready) return;
        checkingReply = true;
        var generation = speechGeneration;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            if (await VerifyCurrentTurnAsync()) return;
            var reply = await new AgentSessions(http, runtime).LatestReplyAsync(session, readFrom, timeout.Token);
            if (reply is null || closing || generation != speechGeneration
                || AgentConfiguration.SessionId(Chat.Source, runtime.AgentPort, settings.LastProject) != session) return;
            readFrom = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 1;
            if (conversation.Waiting) DictationStatus.Text = "Leyendo respuesta…";
            var completed = await SpeakAsync(reply);
            if (completed && conversation.Waiting && !closing && ReadReplies.IsChecked == true)
            {
                if (!IsActive || !ChatHost.IsVisible || runtime.State != RuntimeState.Ready
                    || session != CurrentSession() || !conversation.FinishPlayback(session))
                {
                    EndConversation();
                    return;
                }
                await CaptureAndInsertAsync(autoSend: true);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            // A newly opened session may not be available until its first request completes.
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or KeyNotFoundException)
        {
            if (closing || generation != speechGeneration) return;
            StopVoiceChat();
            ReadReplies.IsChecked = false;
            DictationStatus.Text = "OpenCode no devolvió una respuesta que se pueda leer.";
        }
        finally { checkingReply = false; }
    }

    private async void Dictate_Click(object sender, RoutedEventArgs e)
    {
        if (conversation.Active) EndConversation();
        else await CaptureAndInsertAsync(autoSend: false);
    }

    private async void VoiceChat_Click(object sender, RoutedEventArgs e)
    {
        if (conversation.Active)
        {
            EndConversation();
            return;
        }
        if (!VoiceAllowed || closing || dictation is not null || Chat.CoreWebView2 is null || Chat.Source is not { } page
            || page.Host != "127.0.0.1" || page.Port != runtime.AgentPort) return;
        // Input remains usable even if the selected local synthesizer isn't ready.
        ReadReplies.IsChecked = CanReadReplies();
        conversation.Start(CurrentSession());
        UpdateVoiceChatButton();
        await CaptureAndInsertAsync(autoSend: true);
    }

    private async void TestMicrophone_Click(object sender, RoutedEventArgs e) =>
        await CaptureAndInsertAsync(autoSend: false, preview: true);

    private async Task CaptureAndInsertAsync(bool autoSend, bool preview = false)
    {
        if (!VoiceAllowed) return;
        if (dictation is not null)
        {
            dictation.Cancel();
            DictateButton.IsEnabled = false;
            return;
        }
        var browser = Chat.CoreWebView2;
        var page = Chat.Source;
        var status = preview ? MicrophoneHint : DictationStatus;
        if (closing || (preview ? busy : browser is null || page is null
            || page.Host != "127.0.0.1" || page.Port != runtime.AgentPort))
        {
            if (autoSend) StopVoiceChat();
            return;
        }

        using var capture = new CancellationTokenSource();
        Silence();
        dictation = capture;
        if (preview) TestMicrophone.Content = "Cancelar prueba";
        DictateIcon.Data = StopGeometry;
        DictateButton.Background = RecordingButtonBrush;
        DictateButton.ToolTip = "Detener dictado";
        VoiceChatButton.IsEnabled = autoSend;
        status.Text = "Verificando Whisper · Micrófono apagado";
        DictationDraft.Visibility = Visibility.Collapsed;
        DictationDraft.Clear();
        try
        {
            var model = VoiceTurn.ModelPath(paths);
            if (!await VerifiedDownloader.MatchesAsync(model, VoiceTurn.Model, capture.Token))
            {
                if (closing || capture.IsCancellationRequested) return;
                // The download dialog deactivates the window. It never starts a conversation.
                if (autoSend)
                {
                    conversation.Stop();
                    UpdateVoiceChatButton();
                    ReadReplies.IsChecked = false;
                }
                if (MessageBox.Show(this, "¿Descargar Whisper Large v3 Turbo (574 MB) para transcribir en CPU sin conexión? El micrófono seguirá apagado hasta que vuelvas a pulsar el botón.",
                    "Reconocimiento local", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    var progress = new Progress<PreparationProgress>(p =>
                    {
                        if (ReferenceEquals(dictation, capture) && !closing && !capture.IsCancellationRequested)
                            status.Text = $"Whisper · {p.Percentage:0}% · Micrófono apagado";
                    });
                    await new VerifiedDownloader(http).DownloadAsync(VoiceTurn.Model, model, progress, capture.Token);
                    status.Text = "Whisper listo. Volvé a pulsar para hablar.";
                }
                else status.Text = "Micrófono apagado.";
                return;
            }
            if (capture.IsCancellationRequested || closing || (!preview && Chat.Source != page) || !IsActive)
            {
                status.Text = "Micrófono apagado.";
                return;
            }
            status.Text = autoSend ? "Escuchando · Se enviará al terminar" : "Escuchando · Solo dictado";
            float[] samples;
            microphoneOpen = true;
            try
            {
                do { samples = await LocalDictation.CaptureAsync(capture.Token); }
                while (samples.Length == 0 && autoSend && conversation.Active && ReadReplies.IsChecked == true
                    && IsActive && !closing && Chat.Source == page && !capture.IsCancellationRequested);
            }
            finally { microphoneOpen = false; }
            if (capture.IsCancellationRequested || closing) return;
            status.Text = "Micrófono apagado · Transcribiendo en CPU…";
            var spoken = await LocalDictation.TranscribeAsync(model, samples, capture.Token);
            if (capture.IsCancellationRequested || closing) return;
            if (spoken.Length == 0)
            {
                status.Text = "No se reconoció voz. Probá de nuevo.";
                return;
            }
            if (preview)
            {
                status.Text = $"Micrófono apagado · {spoken}";
                return;
            }
            if (browser is null || page is null) return;
            bool submit = autoSend && conversation.Active && IsActive && !VoiceTurn.HasRepeatedOpening(spoken);
            if (submit) readFrom = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var inserted = ReferenceEquals(Chat.CoreWebView2, browser) && Chat.Source == page
                && await browser.ExecuteScriptAsync(OpenCodeStartup.InsertDictation(page, spoken, submit)) == "true";
            if (capture.IsCancellationRequested || closing) return;
            if (inserted)
            {
                if (submit)
                {
                    if (ReadReplies.IsChecked == true && conversation.Submitted(CurrentSession()))
                    {
                        status.Text = "Esperando respuesta…";
                    }
                    else
                    {
                        status.Text = "Mensaje enviado · Respuesta solo en texto.";
                    }
                }
                else
                {
                    status.Text = "Revisá el texto en el chat antes de enviarlo.";
                }
            }
            else
            {
                status.Text = "Copiá el texto dictado al chat.";
                DictationDraft.Text = spoken;
                DictationDraft.Visibility = Visibility.Visible;
            }
        }
        catch (OperationCanceledException) when (capture.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (closing || capture.IsCancellationRequested) return;
            status.Text = "Whisper local · " + ex.Message;
        }
        finally
        {
            if (capture.IsCancellationRequested) status.Text = preview ? "Micrófono apagado" : "";
            if (preview) TestMicrophone.Content = "Probar micrófono";
            dictation = null;
            if (autoSend && !conversation.Waiting) StopVoiceChat();
            DictateIcon.Data = MicGeometry;
            DictateButton.Background = IdleButtonBrush;
            DictateButton.ToolTip = "Dictar mensaje";
            DictateButton.IsEnabled = VoiceChatButton.IsEnabled = VoiceAllowed;
            if (!VoiceAllowed) UpdateVoiceUiState();
        }
    }
    private void ChooseModelDirectory_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Dónde querés guardar el modelo", Multiselect = false };
        if (dialog.ShowDialog(this) != true) return;
        settings.ModelDirectory = dialog.FolderName;
        switch (settings.EngineMode)
        {
            case EngineMode.Glimmer: settings.ImportedGlimmerModel = ""; break;
            case EngineMode.Basalt when settings.UseUncensored: settings.ImportedUncensoredModel = ""; break;
            case EngineMode.Basalt: settings.ImportedBasaltModel = ""; break;
            case EngineMode.Qwen4: break;
            case EngineMode.Inkling: settings.ImportedInklingModel = ""; break;
            default: settings.ImportedModel = ""; break;
        }
        SyncInstalledGlimmer();
        paths.SaveSettings(settings); ModelLocation.Text = settings.ModelDirectory; RefreshControls();
    }
    private (string Path, DownloadAsset Asset) VerificationTarget() => runtime.Glimmer is { } glimmer
        ? (glimmer.Pack, GlimmerProfile.Model)
        : (paths.ActiveModelPath(settings), ReleaseProfile.ModelFor(settings));

    private async void VerifyModel_Click(object sender, RoutedEventArgs e) => await RunOperationAsync(async ct =>
    {
        var files = new List<(string Path, DownloadAsset Asset)>
        {
            VerificationTarget()
        };
        if (settings.EngineMode == EngineMode.Qwen4)
            files.Add((QwenPlannerProfile.ModelPath(paths, settings, QwenPlannerProfile.Embeddings), QwenPlannerProfile.Embeddings));
        if (settings.EngineMode == EngineMode.Inkling)
            files.Add((paths.InklingDraftPath(settings), InklingProfile.Draft));
        StatusPanel.Visibility = Visibility.Visible;
        try
        {
            foreach (var (path, asset) in files)
            {
                StatusLabel.Text = $"Verificando {asset.Name}…";
                DetailLabel.Text = "Comprobación completa con SHA-256";
                Progress.IsIndeterminate = true;
                if (!await ModelIntegrity.VerifyAsync(paths, path, asset, ct, force: true, progress: (done, total) =>
                    Dispatcher.Invoke(() =>
                    {
                        Progress.IsIndeterminate = false;
                        Progress.Value = total > 0 ? 100d * done / total : 0;
                        DetailLabel.Text = $"{done / 1073741824d:N1} de {total / 1073741824d:N1} GiB · {Progress.Value:0} %";
                    })))
                    throw new InvalidDataException(asset == GlimmerProfile.Model
                        ? "El paquete local de Glimmer no coincide con la versión verificada."
                        : $"Falta {asset.Name} o su contenido no coincide. Usá Preparar IA para repararlo.");
            }
            StatusLabel.Text = "Integridad del modelo verificada.";
            DetailLabel.Text = "La huella SHA-256 coincide con la esperada.";
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            StatusLabel.Text = "Verificación cancelada.";
            DetailLabel.Text = "Los archivos del modelo se conservaron.";
        }
    });
    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        var inkling = settings.EngineMode == EngineMode.Inkling;
        var asset = ReleaseProfile.ModelFor(settings);
        var dialog = new OpenFileDialog { Title = "Seleccioná " + asset.FileName, Filter = settings.EngineMode == EngineMode.Glimmer ? "Glimmer (*.muse)|*.muse" : settings.EngineMode == EngineMode.Basalt ? "Modelo Basalt (*.basalt)|*.basalt" : inkling ? "Modelo GGUF (*.gguf)|*.gguf" : "Modelo NInfer (*.ninfer)|*.ninfer" };
        if (dialog.ShowDialog(this) != true) return;
        await RunOperationAsync(async ct =>
        {
            StatusLabel.Text = "Verificando el modelo elegido...";
            if (!await ModelIntegrity.VerifyAsync(paths, dialog.FileName, asset, ct, force: true)) throw new InvalidDataException("Ese archivo no coincide con el modelo de esta versión.");
            if (settings.EngineMode == EngineMode.Glimmer) settings.ImportedGlimmerModel = dialog.FileName;
            else if (settings.EngineMode == EngineMode.Basalt && settings.UseUncensored) settings.ImportedUncensoredModel = dialog.FileName;
            else if (settings.EngineMode == EngineMode.Basalt) settings.ImportedBasaltModel = dialog.FileName;
            else if (inkling) settings.ImportedInklingModel = dialog.FileName;
            else settings.ImportedModel = dialog.FileName;
            SyncInstalledGlimmer();
            paths.SaveSettings(settings); ModelLocation.Text = dialog.FileName;
            StatusLabel.Text = "Modelo verificado. Preparar IA descargará solo los componentes que falten.";
        });
    }
    private async void Prepare_Click(object sender, RoutedEventArgs e)
    {
        if (busy || closing) return;
        if (LicenseCheck.IsChecked != true) { StatusLabel.Text = "Revisá las licencias y confirmá que las aceptás antes de preparar la IA."; return; }
        preparing = true; preparationPaused = false;
        try { await RunOperationAsync(async ct =>
        {
            hardware = await HardwareDetector.DetectAsync(ct); if (hardware.Problem is { } problem) throw new InvalidOperationException(problem);
            var selectedEngine = settings.EngineMode;
            ApplyHardwareProfile();
            if (settings.EngineMode != selectedEngine) throw new InvalidOperationException("Cambió el perfil de la placa. Revisá las licencias del perfil seleccionado y volvé a preparar la IA.");
            PreparationStorage.Check(paths, settings);
            settings.LicenseAccepted = true; paths.SaveSettings(settings);
            var progress = new Progress<PreparationProgress>(p =>
            {
                if (ct.IsCancellationRequested || closing) return;
                StatusLabel.Text = p.Stage; Progress.IsIndeterminate = p.Percentage is null; if (p.Percentage is { } value) Progress.Value = value;
                DetailLabel.Text = p.TransferDetails;
            });
            await provisioner.PrepareAsync(settings, progress, ct);
            StatusLabel.Text = "IA preparada. Pulsá Iniciar IA para abrir el chat.";
        }); }
        finally { preparing = false; RefreshControls(); }
    }
    private bool CanBrowse => OwnChat && settings.Mode == AppMode.Programming && File.Exists(paths.AgentExe)
        && runtime.State is RuntimeState.Stopped or RuntimeState.Error;

    private async void BrowseChats_Click(object sender, RoutedEventArgs e) => await RunOperationAsync(OpenHistoryAsync);

    private Task OpenHistoryAsync(CancellationToken ct) => OpenHistoryAsync(ct, settings.LastProject, null);

    private async Task OpenHistoryAsync(CancellationToken ct, string project, string? selected)
    {
        if (!CanBrowse) return;
        StatusLabel.Text = "Abriendo chats sin iniciar la IA…";
        try
        {
            var url = await runtime.BrowseAsync(project, ct);
            if (selected != null) url = await runtime.History!.SelectedAsync(project, selected, ct);
            await OpenChatAsync(url);
        }
        catch
        {
            if (runtime.Browsing) await runtime.StopAsync();
            SetChatVisible(false);
            WelcomePane.Visibility = Visibility.Visible;
            throw;
        }
    }

    private async void Start_Click(object sender, RoutedEventArgs e) => await RunOperationAsync(async ct =>
    {
        if (settings.Mode == AppMode.Programming && runtime.ProcessesHealthy && Chat.Source is not null)
        {
            WelcomePane.Visibility = Visibility.Collapsed;
            SetChatVisible(true);
            return;
        }
        hardware = await HardwareDetector.DetectAsync(ct); if (hardware.Problem is { } problem) throw new InvalidOperationException(problem);
        if (settings.Mode == AppMode.Visual)
        {
            if (visualPane.StartProblem is { Length: > 0 } reason)
            {
                StatusLabel.Text = reason;
                DetailLabel.Text = "Revisá Modelos y descargas en el panel visual; lo descargado se reutiliza.";
                return;
            }
            await runtime.StopAsync(); await visualPane.StartAsync(ct); UpdateConfigurationSummary(); return;
        }
        await visualPane.StopAsync();
        ApplyHardwareProfile();
        var gpu = hardware.SelectedGpu!;
        GpuProfiles.ValidateBackend(settings);
        if (runtime.State!=RuntimeState.Ready && CanReleaseIdle)
        {
            await YieldIdleAsync(ct);
            gpu=hardware.SelectedGpu!;
        }
        if (runtime.State != RuntimeState.Ready && ChatMemoryProblem(settings.ContextTokens, hardware) is { } issue)
            throw new InvalidOperationException(issue);
        var selected = runtime.Browsing ? CurrentSession() : null;
        var project = settings.LastProject;
        if (selected != null)
        {
            var chat = await runtime.History!.GetAsync(selected, ct);
            if (chat == null || !Directory.Exists(chat.Directory))
                throw new InvalidOperationException("La carpeta del chat no está disponible. Podés seguir leyendo el historial.");
            project = chat.Directory;
        }
        Task<string> StartModel() => WithLoadProgressAsync(
            () => runtime.StartAsync(settings, gpu, project, ct, (PermissionMode)PermissionChoice.SelectedIndex, selected), ct);
        if (runtime.Browsing)
            await StartFromHistoryAsync(StartModel, project, selected, ct);
        else
            await OpenChatAsync(await StartModel());
    });

    private async Task StartFromHistoryAsync(Func<Task<string>> startModel, string project, string? selected, CancellationToken ct)
    {
        // Keep the read-only document on screen while the local agent changes.
        StatusPanel.Visibility = Visibility.Collapsed;
        ShowTransition("Preparando el inicio", "Podés seguir leyendo la conversación.");
        ModelStartup.Visibility = Visibility.Visible;
        CancelStartup.IsEnabled = true;
        try
        {
            await runtime.StopAsync();
            var url = await startModel();
            ShowTransition("Abriendo el chat", "El modelo ya está listo.");
            await OpenChatAsync(url);
        }
        catch (Exception ex) when (!closing)
        {
            CancelStartup.IsEnabled = false;
            ShowTransition("Volviendo al historial", "Recuperando la conversación con la IA apagada.");
            if (runtime.State == RuntimeState.Ready) await runtime.StopAsync();
            await OpenHistoryAsync(memoryLifetime.Token, project, selected);
            if (ex is OperationCanceledException && ct.IsCancellationRequested) return;
            throw;
        }
        finally { ModelStartup.Visibility = Visibility.Collapsed; }
    }
    private async Task OpenChatAsync(string url)
    {
        try
        {
            if (!browserReady)
            {
                var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(paths.Root, "browser"));
                await Chat.EnsureCoreWebView2Async(environment);
                if (OwnChat) InstallWorkspace(Chat.CoreWebView2);
                else await Chat.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(OpenCodeStartup.ChatAppearance);
                if (ReleaseProfile.AgentV2)
                    OpenCodeStartup.AuthenticateV2(Chat.CoreWebView2, () => (runtime.AgentPort, runtime.AgentPassword));
                Chat.CoreWebView2.BasicAuthenticationRequested += (_, e) =>
                {
                    if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) && uri.Host == "127.0.0.1" && uri.Port == runtime.AgentPort)
                    { e.Response.UserName = "opencode"; e.Response.Password = runtime.AgentPassword; }
                    else e.Cancel = true;
                };
                Chat.CoreWebView2.PermissionRequested += (_, e) =>
                {
                    if (e.PermissionKind == CoreWebView2PermissionKind.Microphone)
                        e.State = CoreWebView2PermissionState.Deny;
                };
                Chat.CoreWebView2.WebMessageReceived += (_, message) =>
                {
                    if (!Uri.TryCreate(message.Source, UriKind.Absolute, out var origin) || origin.Scheme != "http"
                        || origin.Host != "127.0.0.1" || origin.Port != runtime.AgentPort || !Chat.IsVisible || busy) return;
                    if (message.WebMessageAsJson == "\"forja-k\"") FindChat_Click(this, new RoutedEventArgs());
                    if (message.WebMessageAsJson == "\"forja-n\"") NewChat_Click(this, new RoutedEventArgs());
                };
                Chat.CoreWebView2.SourceChanged += (_, _) =>
                {
                    runtime.CancelPreload();
                    VerificationStatus.Visibility = Visibility.Collapsed;
                    if (ChatHost.Visibility == Visibility.Visible) ShowChatPage(Chat.Source);
                    _ = SyncNativeChatAsync();
                    if (microphoneOpen) dictation?.Cancel();
                    if (conversation.Waiting && !conversation.AcceptSession(CurrentSession())) EndConversation();
                };
                Chat.CoreWebView2.NavigationStarting += (_, e) =>
                {
                    File.AppendAllText(Path.Combine(paths.Logs, "browser-navigation.log"), DateTimeOffset.Now + " " + e.Uri + Environment.NewLine);
                    if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) || uri.Host != "127.0.0.1" || uri.Port != runtime.AgentPort
                        || OwnChat && (uri.AbsolutePath != "/" || uri.Scheme != "http" || uri.Query != "" && AgentConfiguration.SessionId(uri, runtime.AgentPort, "") == null)) e.Cancel = true;
                };
                Chat.CoreWebView2.NavigationCompleted += (_, e) => File.AppendAllText(Path.Combine(paths.Logs, "browser-navigation.log"), $"Completed success={e.IsSuccess} status={e.HttpStatusCode} error={e.WebErrorStatus}" + Environment.NewLine);
                Chat.CoreWebView2.NewWindowRequested += (_, e) => { e.Handled = true; if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) && uri.Scheme == "https") OpenExternal(uri.AbsoluteUri); };
                Chat.CoreWebView2.Settings.IsPasswordAutosaveEnabled = false;
                Chat.CoreWebView2.Settings.IsGeneralAutofillEnabled = false;
                browserReady = true;
            }
            ActiveChat.Text = "Nuevo chat";
            if (OwnChat || Chat.Source is not { } source || source.Port != runtime.AgentPort
                || await Chat.CoreWebView2.ExecuteScriptAsync(OpenCodeStartup.SwitchSession(url)) != "true")
                Chat.CoreWebView2.Navigate(url);
            WelcomePane.Visibility = Visibility.Collapsed;
            SetChatVisible(true);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            await runtime.StopAsync(); throw new InvalidOperationException("Falta Microsoft Edge WebView2 Runtime. Esta versión de desarrollo requiere instalarlo desde Microsoft; el instalador final lo preparará automáticamente.");
        }
    }
    private async void Stop_Click(object sender, RoutedEventArgs e) => await RunOperationAsync(async ct =>
    {
        dictation?.Cancel();
        if (ChatHost.Visibility == Visibility.Visible && OwnChat && runtime.ProcessesHealthy)
        {
            await StopInChatAsync(ct);
            return;
        }
        await runtime.StopAsync();
        await visualPane.StopAsync();
        SetChatVisible(false);
        ApplyWorkspaceToUi();
        StatusLabel.Text = "IA detenida. Tus archivos y creaciones siguen guardados.";
    });
    private async Task StopInChatAsync(CancellationToken ct)
    {
        var selected = CurrentSession();
        var project = settings.LastProject;
        ShowTransition("Deteniendo la IA", "Liberando memoria y volviendo al modo de lectura.");
        CancelStartup.Visibility = Visibility.Collapsed;
        ModelStartup.Visibility = Visibility.Visible;
        try
        {
            StopVoiceChat();
            ReadReplies.IsChecked = false;
            Silence();
            await runtime.StopAsync();
            await visualPane.StopAsync();
            if (!closing) await OpenHistoryAsync(ct, project, selected);
        }
        finally
        {
            ModelStartup.Visibility = Visibility.Collapsed;
            CancelStartup.Visibility = Visibility.Visible;
        }
    }
    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (ModelStartup.IsVisible)
        {
            CancelStartup.IsEnabled = false;
            ShowTransition("Cancelando el inicio", "Liberando la memoria del modelo.");
        }
        if (preparing || visualPane.IsPreparing) { preparationPaused = true; StatusLabel.Text = "Pausando y guardando el progreso..."; }
        operation?.Cancel();
    }
    private void Logs_Click(object sender, RoutedEventArgs e) => Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true, Arguments = '"' + paths.Logs + '"' });
    private static bool PortableInstall => File.Exists(Path.Combine(AppContext.BaseDirectory, "portable.flag"));
    private Task<AppUpdate?>? updateCheck;
    private readonly DispatcherTimer updateTimer = new() { Interval = TimeSpan.FromMinutes(30) };
    private bool installerReady;
    private string UpdatePath(AppUpdate update) => Path.Combine(paths.Root, "updates", update.Asset.FileName);

    private async Task<AppUpdate?> QueryUpdatesAsync(Func<CancellationToken, Task<AppUpdate?>>? check = null)
    {
        if (updateCheck != null) return await updateCheck;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(memoryLifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            updateCheck = check != null ? check(timeout.Token) :
                AppUpdates.CheckAsync(http, ReleaseProfile.Version, PortableInstall, timeout.Token);
            var update = await updateCheck;
            var ready = update != null && !PortableInstall &&
                await VerifiedDownloader.MatchesAsync(UpdatePath(update), update.Asset, timeout.Token);
            if (!closing && !exiting) ShowUpdateBadge(update, ready);
            return update;
        }
        finally { updateCheck = null; }
    }

    private void ShowUpdateBadge(AppUpdate? update, bool ready)
    {
        SpinnerRotation.BeginAnimation(RotateTransform.AngleProperty, null);
        DownloadSpinner.Visibility = Visibility.Collapsed;
        availableUpdate = update;
        installerReady = update != null && ready && !PortableInstall;
        UpdateBadge.Visibility = update == null ? Visibility.Collapsed : Visibility.Visible;
        UpdateArrow.Visibility = installerReady ? Visibility.Collapsed : Visibility.Visible;
        RestartArrow.Visibility = installerReady ? Visibility.Visible : Visibility.Collapsed;
        UpdateCircle.Fill = installerReady ? Brushes.LightSkyBlue : Brushes.Aquamarine;
        BadgeCaption.Visibility = installerReady ? Visibility.Visible : Visibility.Collapsed;
        BadgeCaption.Text = installerReady ? "Reiniciar" : "";
        BadgeCaption.Foreground = Brushes.LightSkyBlue;
        var label = update == null ? "" : installerReady
            ? $"Instalar Forja {update.Version} y reiniciar"
            : $"Descargar Forja {update.Version}";
        UpdateBadge.ToolTip = label;
        System.Windows.Automation.AutomationProperties.SetName(UpdateBadge, label);
    }

    private void ShowDownloadProgress(PreparationProgress progress)
    {
        if (DownloadSpinner.Visibility != Visibility.Visible)
        {
            UpdateArrow.Visibility = RestartArrow.Visibility = Visibility.Collapsed;
            DownloadSpinner.Visibility = BadgeCaption.Visibility = Visibility.Visible;
            UpdateCircle.Fill = new SolidColorBrush(Color.FromRgb(39, 80, 72));
            BadgeCaption.Foreground = Brushes.Aquamarine;
            if (SystemParameters.ClientAreaAnimation)
                SpinnerRotation.BeginAnimation(RotateTransform.AngleProperty,
                    new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(900)) { RepeatBehavior = RepeatBehavior.Forever });
        }
        var checking = progress.Stage.StartsWith("Verificando", StringComparison.Ordinal) ||
                       progress.Stage.StartsWith("Comprobando", StringComparison.Ordinal);
        BadgeCaption.Text = checking ? "Verificando" : progress.Percentage is { } pct ? $"{pct:0}%" : "Bajando";
        var label = progress.Percentage is { } value ? $"Descargando Forja · {value:0}%" : progress.Stage;
        UpdateBadge.ToolTip = label;
        System.Windows.Automation.AutomationProperties.SetName(UpdateBadge, label);
    }

    private async Task CheckForUpdatesInBackgroundAsync(Func<CancellationToken, Task<AppUpdate?>>? check = null)
    {
        if (closing || exiting || availableUpdate != null || updateCheck != null) return;
        try { await QueryUpdatesAsync(check); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // An offline launch must still open the local history. Help supports manual retry.
            if (!closing && ex is not OperationCanceledException) Debug.WriteLine(ex.GetType().Name);
        }
    }

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (busy || closing) return;
        var inChat = ChatHost.IsVisible;
        if (inChat) StatusPanel.Visibility = Visibility.Visible;
        await RunOperationAsync(async ct =>
        {
            var portable = PortableInstall;
            var direct = sender == UpdateBadge;
            var update = direct ? availableUpdate : null;
            if (update == null)
            {
                StatusLabel.Text = "Buscando actualizaciones...";
                DetailLabel.Text = $"Versión actual · Forja {ReleaseProfile.Version}";
                update = await QueryUpdatesAsync().WaitAsync(ct);
                if (closing || ct.IsCancellationRequested) return;
                if (update is null)
                {
                    StatusLabel.Text = $"Forja {ReleaseProfile.Version} está al día.";
                    MessageBox.Show(this, StatusLabel.Text, "Actualizaciones de Forja", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
            }
            var destination = UpdatePath(update);
            if (installerReady)
            {
                if (!direct && MessageBox.Show(this, $"Forja {update.Version} ya está descargada. ¿Instalar y reiniciar ahora?",
                    "Actualizaciones de Forja", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                if (!await VerifiedDownloader.MatchesAsync(destination, update.Asset, ct))
                {
                    ShowUpdateBadge(update, false);
                    throw new InvalidDataException("El instalador no está disponible o cambió. Volvé a descargarlo.");
                }
                if (closing || ct.IsCancellationRequested) return;
                StatusLabel.Text = "Actualización verificada. Reiniciando Forja…";
                DetailLabel.Text = "Forja se abrirá al terminar.";
                pendingInstaller = destination;
                return;
            }
            if (!direct && MessageBox.Show(this, $"Versión actual · {ReleaseProfile.Version}\n¿Descargar Forja {update.Version} ahora?",
                "Actualizaciones de Forja", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            StatusLabel.Text = $"Descargando Forja {update.Version}…";
            DetailLabel.Text = "Se comprobará la integridad de la descarga.";
            ShowDownloadProgress(new(StatusLabel.Text));
            try
            {
                await new VerifiedDownloader(http).DownloadAsync(update.Asset, destination, new Progress<PreparationProgress>(p =>
                {
                    if (ct.IsCancellationRequested || closing || DownloadSpinner.Visibility != Visibility.Visible) return;
                    ShowDownloadProgress(p);
                    StatusLabel.Text = UpdateBadge.ToolTip.ToString();
                    Progress.IsIndeterminate = p.Percentage is null;
                    DetailLabel.Text = p.TransferDetails;
                    if (p.Percentage is { } value) Progress.Value = value;
                }), ct);
            }
            finally { ShowUpdateBadge(update, false); }
            ct.ThrowIfCancellationRequested();
            if (portable)
            {
                StatusLabel.Text = "Portable descargado y verificado.";
                DetailLabel.Text = "Cerrá la aplicación, extraé el ZIP en una carpeta nueva y copiá la carpeta datos de tu portable anterior. No borres los datos anteriores hasta comprobar que funciona.";
                Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true, Arguments = "/select,\"" + destination + "\"" });
            }
            else
            {
                if (closing) return;
                ShowUpdateBadge(update, true);
                StatusLabel.Text = $"Forja {update.Version} descargada y verificada.";
                DetailLabel.Text = "Pulsá el ícono azul junto a tu nombre o usá Ayuda para instalar y reiniciar.";
            }
        }, updating: true);
        if (inChat && ChatHost.IsVisible && !closing && pendingInstaller == null)
            StatusPanel.Visibility = Visibility.Collapsed;
        if (pendingInstaller is not null && !closing) Close();
    }
    private void Versions_Click(object sender, RoutedEventArgs e) => OpenExternal(AppUpdates.ReleasesUrl);
    private void Licenses_Click(object sender, RoutedEventArgs e) => OpenExternal(settings.EngineMode switch
    {
        EngineMode.Glimmer => GlimmerProfile.Page,
        EngineMode.Basalt when settings.UseUncensored => BasaltProfile.AlternativePage,
        EngineMode.Basalt => "https://huggingface.co/jesdga/Qwen4-35B-A3B-Basalt",
        EngineMode.Qwen4 => "https://huggingface.co/ISTA-DASLab/Qwen4-35B-A3B-GSQ-RCO-GGUF",
        EngineMode.Inkling => InklingProfile.ModelPage,
        _ => "https://huggingface.co/fyb1214/Swift-1.5-Qwen3.8-27B-GSQ-RCO-NInfer/tree/7da3e38b9ee7a6c8888cf2112d3c5a48a952a2a8"
    });
    private static void OpenExternal(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    private void LogError(Exception error)
    {
        Directory.CreateDirectory(paths.Logs);
        File.AppendAllText(Path.Combine(paths.Logs, "application-errors.log"), DateTimeOffset.Now + " " + error + Environment.NewLine);
    }
    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (exiting) return; e.Cancel = true;
        if (closing) return;
        dictation?.Cancel();
        closing = true; RefreshControls();
        // Leave WPF's native Closing callback before dialogs, disposal or a second Close.
        _ = Dispatcher.BeginInvoke(new Action(async () => await FinishClosingAsync()));
    }
    private async Task FinishClosingAsync()
    {
        var confirmed = pendingInstaller != null || (closeConfirmationForTest?.Invoke() ?? MessageBox.Show(this,
            "¿Querés cerrar Forja? Se detendrá la IA, se liberará su memoria y se pausarán las descargas. Tus proyectos y chats se conservan.",
            "Cerrar Forja 50", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes);
        if (!confirmed)
        { pendingInstaller = null; closing = false; RefreshControls(); return; }
        dictation?.Cancel(); operation?.Cancel(); healthTimer.Stop(); memoryTimer.Stop(); memoryLifetime.Cancel();
        try
        {
            await CloseAssistantAsync();
            await StopLightChatAsync();
            if (operationFinished is { } pending) await pending.Task;
            await runtime.DisposeAsync();
            await visualPane.DisposeAsync();
        }
        catch (Exception ex)
        {
            pendingInstaller = null;
            LogError(ex); closing = false; healthTimer.Start(); RefreshControls();
            StatusLabel.Text = "No se pudo terminar de detener la IA. Revisá Diagnóstico y volvé a intentar cerrar.";
            return;
        }
        try { Chat.Dispose(); } catch (Exception ex) { LogError(ex); }
        if (pendingInstaller is { } installer)
        {
            try
            {
                using var setup = Process.Start(AppUpdates.SilentSetup(installer, AppContext.BaseDirectory))
                    ?? throw new InvalidOperationException("No se pudo iniciar la actualización.");
            }
            catch (Exception ex)
            {
                LogError(ex);
                MessageBox.Show(this, "La actualización está verificada pero no se pudo abrir el instalador. Podés ejecutarlo manualmente:\n" + installer, "Forja 50");
            }
        }
        http.Dispose(); exiting = true; Close();
    }
}
