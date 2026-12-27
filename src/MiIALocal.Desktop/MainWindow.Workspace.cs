using Microsoft.Web.WebView2.Core;
using MiIALocal.Core;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;

namespace MiIALocal.Desktop;

internal static class WorkspaceDocument
{
    private static string Read(string name)
    {
        using var reader = new StreamReader(typeof(WorkspaceDocument).Assembly.GetManifestResourceStream("Workspace.Chat." + name)!);
        return reader.ReadToEnd();
    }
    private static readonly string Template = Read("html").Replace("__STYLE__", Read("css")).Replace("__SCRIPT__", Read("js"));

    internal static string Render(object configuration) => Template
        .Replace("__NONCE__", Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)))
        .Replace("__CONFIG__", JsonSerializer.Serialize(configuration));

    internal static void Attach(CoreWebView2 browser, Func<int> port, Func<object> configuration)
    {
        browser.AddWebResourceRequestedFilter("http://127.0.0.1:*/*", CoreWebView2WebResourceContext.Document,
            CoreWebView2WebResourceRequestSourceKinds.Document);
        browser.WebResourceRequested += (_, e) =>
        {
            if (e.ResourceContext != CoreWebView2WebResourceContext.Document ||
                !Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var uri) || uri.AbsolutePath != "/"
                || uri.Host != "127.0.0.1" || uri.Port != port()) return;
            var html = Render(configuration());
            e.Response = browser.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(html)),
                200, "OK", "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
        };
    }
}

public partial class MainWindow
{
    private readonly PcDiagnostics pcDiagnostics = new();
    private bool OwnChat => ReleaseProfile.AgentV2 && !settings.ClassicChat;
    private HashSet<string> activeChats = [];
    private readonly DispatcherTimer voiceSync = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private string lastVoiceState = "";

    private async void ClassicChat_Click(object sender, RoutedEventArgs args)
    {
        await RunOperationAsync(async _ =>
        {
            await ReleaseBrowserForCleanupAsync();
            settings.ClassicChat = ClassicChat.IsChecked == true;
            paths.SaveSettings(settings);
        });
    }

    private void InstallWorkspace(CoreWebView2 browser)
    {
        WorkspaceDocument.Attach(browser, () => runtime.AgentPort, () => new
        {
            fontSize = Math.Clamp(settings.ChatFontSize, 13, 21), engine = ChatEngine.Text, gpu = hardware?.SelectedGpu?.Profile, limit = settings.ContextTokens,
            browsing = runtime.Browsing, permission = PermissionChoice.SelectedIndex, voice = !runtime.Browsing && VoiceAllowed, vision = settings.EngineMode == EngineMode.Basalt
        });
        browser.WebMessageReceived += WorkspaceMessage;
        voiceSync.Tick -= SyncVoice;
        voiceSync.Tick += SyncVoice;
        voiceSync.Start();
        Closed += (_, _) => voiceSync.Stop();
    }

    private void SyncVoice(object? sender, EventArgs e)
    {
        if (closing || !OwnChat || !Chat.IsVisible || !VoiceAllowed || CurrentSession() is not { } sid) return;
        var state = JsonSerializer.Serialize(new { sid, type = "voice", label = VoiceChatLabel.Text, status = DictationStatus.Text,
            read = ReadReplies.IsChecked == true, available = ReadReplies.IsEnabled, recording = microphoneOpen });
        if (lastVoiceState == state) return;
        try { Chat.CoreWebView2?.PostWebMessageAsJson(state); lastVoiceState = state; }
        catch (InvalidOperationException) { }
    }

    private async void WorkspaceMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        if (closing || !OwnChat || !Chat.IsVisible || CurrentSession() is not { } sid || runtime.History is not { } history
            || !Uri.TryCreate(args.Source, UriKind.Absolute, out var uri) || uri != Chat.Source
            || AgentConfiguration.SessionId(uri, runtime.AgentPort, "") != sid) return;
        bool Valid() => !closing && CurrentSession() == sid && history == runtime.History && Chat.IsVisible;
        void Send(object message)
        {
            if (Valid()) Chat.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(message));
        }
        try
        {
            using var doc = JsonDocument.Parse(args.WebMessageAsJson);
            var data = doc.RootElement;
            if (data.ValueKind != JsonValueKind.Object || data.GetProperty("sid").GetString() != sid) return;
            var action = data.GetProperty("action").GetString();
            data.TryGetProperty("value", out var value);
            if (busy && action is not ("ready" or "refresh")) return;
            var ct = memoryLifetime.Token;
            switch (action)
            {
                case "cancelPreload": runtime.CancelPreload(); return;
                case "font" when value.TryGetInt32(out var size) && size is >= 13 and <= 21:
                    settings.ChatFontSize = size;
                    paths.SaveSettings(settings);
                    return;
                case "export" when value.GetString() is { Length: > 0 } markdown:
                    var save = new Microsoft.Win32.SaveFileDialog
                    {
                        Title = "Guardar mensajes cargados", Filter = "Markdown (*.md)|*.md",
                        FileName = "Conversación.md", OverwritePrompt = true
                    };
                    if (save.ShowDialog(this) == true && Valid()) await File.WriteAllTextAsync(save.FileName, markdown, ct);
                    return;
                case "sidebar": ToggleSidebar_Click(this, new()); return;
                case "project": ChooseProject_Click(this, new()); return;
                case "diagnostics" when value.TryGetInt32(out var diagnosticId):
                    string? report = null;
                    try { report = await pcDiagnostics.ReadAsync(hardware?.SelectedGpu, ct); }
                    catch (Exception ex) when (ex is IOException or InvalidOperationException or OperationCanceledException or System.ComponentModel.Win32Exception) { }
                    Send(new { sid, type = "memory", requestId = diagnosticId, reading = report });
                    return;
                case "memory" when value.TryGetInt32(out var requestId):
                    string? reading = null;
                    if (hardware?.SelectedGpu is { } gpu)
                    {
                        try
                        {
                            var sample = await HardwareDetector.ReadMemoryAsync(gpu.Index, ct);
                            reading = HardwareDetector.MemoryReading(gpu, sample, HardwareDetector.RamSample(), DateTimeOffset.Now, runtime.BeforeLoad);
                        }
                        catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException or System.ComponentModel.Win32Exception or TimeoutException) { }
                    }
                    Send(new { sid, type = "memory", requestId, reading });
                    return;
                case "stats":
                    var ram = HardwareDetector.RamSample();
                    Send(new { sid, type = "stats", value = $"Equipo · RAM en uso {ram.Used / 1024d:N1} GiB · Libre {ram.Free / 1024d:N1} GiB\nVRAM · {VramUsage.Text}" });
                    return;
                case "turnIdle":
                    await VerifyCurrentTurnAsync();
                    return;
                case "refresh":
                    await RefreshChatsAsync(true);
                    return;
                case "settings": ChatSettings_Click(this, new()); return;
                case "global": EditInstructions_Click(this, new()); return;
                case "talk" when VoiceAllowed: VoiceChat_Click(this, new()); return;
                case "mic" when VoiceAllowed: Dictate_Click(this, new()); return;
                case "sound" when VoiceAllowed && ReadReplies.IsEnabled: ReadReplies.IsChecked = ReadReplies.IsChecked != true; return;
                case "silence": Silence_Click(this, new()); return;
                case "fallback":
                    if (MessageBox.Show(this, "¿Abrir la interfaz original? Se conservará el historial. El borrador y los adjuntos sin enviar se perderán. Podés volver al diseño de Forja con la IA detenida.",
                        "Interfaz de chat", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    await RunOperationAsync(async _ =>
                    {
                        EndConversation();
                        await ReleaseBrowserForCleanupAsync();
                        settings.ClassicChat = true;
                        ClassicChat.IsChecked = true;
                        paths.SaveSettings(settings);
                        await OpenChatAsync(AgentConfiguration.ChatUrl(runtime.AgentPort, sid));
                    });
                    return;
            }
            var chat = await history.GetAsync(sid, ct);
            if (chat == null || !Valid()) return;
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(chat.Directory.ToUpperInvariant())));
            var ruleFile = Path.Combine(paths.Root, "preferences", key + ".txt");
            switch (action)
            {
                case "captureEdits":
                case "checkEdits":
                    var auditId = value.GetProperty("requestId").GetInt32();
                    var turn = value.GetProperty("turn").GetGuid();
                    try
                    {
                        if (action == "captureEdits")
                        {
                            var files = value.GetProperty("files").EnumerateArray().Take(24)
                                .Select(f => f.GetString()!).ToArray();
                            var snapshot = await Task.Run(() => EditEvidence.Capture(chat.Directory, files), ct);
                            if (!Valid()) return;
                            history.RememberSnapshot(sid, turn, snapshot);
                            Send(new { sid, type = "audit", requestId = auditId, result = true });
                        }
                        else
                        {
                            var changes = value.GetProperty("changes").EnumerateArray().Take(64)
                                .Select(c => new EditEvidence.Change(c.GetProperty("file").GetString()!,
                                    c.GetProperty("patch").GetString())).ToArray();
                            var snapshot = history.Snapshot(sid, turn);
                            var result = await Task.Run(() => (snapshot ?? EditEvidence.Capture(chat.Directory, []))
                                .Check(changes), ct);
                            Send(new { sid, type = "audit", requestId = auditId, result });
                        }
                    }
                    catch (Exception error) when (error is not OutOfMemoryException)
                    {
                        Send(new { sid, type = "audit", requestId = auditId });
                    }
                    return;
                case "saveVersion":
                case "readVersion":
                    var versionRequest = value.GetProperty("requestId").GetInt32();
                    try
                    {
                        object result = action == "saveVersion"
                            ? await Task.Run(() => history.SaveVersion(sid, value.GetProperty("messages")), ct)
                            : await history.ReadVersionAsync(sid, value.GetProperty("key").GetString()!, ct);
                        Send(new { sid, type = "version", requestId = versionRequest, result });
                    }
                    catch (Exception error) when (error is not OutOfMemoryException)
                    {
                        Send(new { sid, type = "version", requestId = versionRequest, error = "No se pudo acceder a la versión local del mensaje." });
                    }
                    return;
                case "ready":
                    if (settings.EngineMode == EngineMode.Basalt) runtime.PrepareChat(sid, settings.ContextTokens);
                    lastVoiceState = "";
                    var rules = File.Exists(ruleFile) ? await File.ReadAllTextAsync(ruleFile, ct) : "";
                    Send(new { sid, type = "ready", rules });
                    return;
                case "rules" when value.GetString() is { Length: <= 6000 } text:
                    AppPaths.AtomicWrite(ruleFile, text);
                    Send(new { sid, type = "rules", rules = text });
                    Send(new { sid, type = "saved", value = "Preferencias del proyecto guardadas." });
                    return;
                case "open" when value.GetString() is { } fork && AgentConfiguration.ValidSessionId(fork):
                    if (await history.GetAsync(fork, ct) is { } next && next.Directory.Equals(chat.Directory, StringComparison.OrdinalIgnoreCase) && Valid())
                        await NavigateChatAsync(_ => Task.FromResult(AgentConfiguration.ChatUrl(runtime.AgentPort, fork)));
                    return;
                case "permission" when value.TryGetInt32(out var mode) && Enum.IsDefined((PermissionMode)mode):
                    if ((await history.ActiveAsync(ct)).Count > 0 || !Valid()) throw new InvalidOperationException("Esperá a que terminen las tareas.");
                    PermissionChoice.SelectedIndex = mode;
                    if (PermissionChoice.SelectedIndex != mode || hardware?.SelectedGpu is not { } gpu) return;
                    await RunOperationAsync(async token =>
                    {
                        EndConversation();
                        await runtime.StartAsync(settings, gpu, chat.Directory, token, (PermissionMode)mode);
                        await OpenChatAsync(AgentConfiguration.ChatUrl(runtime.AgentPort, sid));
                    });
                    return;
                case "undo" when PermissionChoice.SelectedIndex != (int)PermissionMode.ReadOnly:
                    var file = value.GetProperty("file").GetString()!;
                    var patch = await history.ReviewPatchAsync(sid, value.GetProperty("message").GetString()!,
                        value.GetProperty("index").GetInt32(), file, ct);
                    if (!Valid() || MessageBox.Show(this, $"¿Deshacer solo esta edición de {file}?\nSe conservará una copia local del archivo actual.",
                        "Revisar edición", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    if ((await history.ActiveAsync(ct)).Count > 0 || !Valid()) throw new InvalidOperationException("Hay una tarea activa.");
                    var backup = await Task.Run(() => ReviewEdit.Restore(chat.Directory, file, patch, Path.Combine(paths.Root, "review-backups")), ct);
                    MessageBox.Show(this, $"Edición deshecha. Copia de seguridad en {backup}", "Revisión");
                    return;
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (Valid()) MessageBox.Show(this, error.Message, "Forja 50", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
