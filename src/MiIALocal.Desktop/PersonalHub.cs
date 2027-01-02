using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Threading;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

internal sealed class PersonalHub : IDisposable
{
    private readonly string path;
    private readonly Action<string> notify;
    private readonly Func<bool> web;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(15) };
    private readonly CancellationTokenSource lifetime = new();
    internal AjaxPersonal Data { get; private set; } = new();
    internal MaintenanceReport? Report { get; private set; }
    internal Func<EngineWorker[]> Workers { get; init; } = () => [];
    internal Task<string> EnginesAsync(CancellationToken ct) => EngineResources.ReadAsync(Workers(),ct);
    internal bool Busy { get; private set; }
    private bool working, readFailed, deferred;
    private DateTime retry, lastAlert, lastReview;
    internal bool Available => !readFailed;
    internal PersonalHub(AppPaths paths, Action<string> notify, Func<bool> web)
    {
        this.notify = notify;
        this.web = web;
        path = Path.Combine(paths.Root, "assistant", "personal.dat");
        Reload();
        timer.Tick += Tick;
        if (!readFailed) timer.Start();
    }

    private void Reload()
    {
        try
        {
            Data = File.Exists(path) ? JsonSerializer.Deserialize<AjaxPersonal>(
                ProtectedData.Unprotect(Convert.FromBase64String(File.ReadAllText(path)), null, DataProtectionScope.CurrentUser))
                ?? throw new InvalidDataException() : new();
        }
        catch { readFailed = true; timer.Stop(); }
    }

    internal void Save()
    {
        if (readFailed) throw new IOException("No se pudo leer tu perfil personal.");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            AppPaths.AtomicWrite(path, Convert.ToBase64String(ProtectedData.Protect(
                JsonSerializer.SerializeToUtf8Bytes(Data), null, DataProtectionScope.CurrentUser)));
        }
        catch { Reload(); throw; }
    }

    private readonly Dictionary<string,long> incidents = new();
    internal void Incident(string engine)
    {
        if (readFailed || lifetime.IsCancellationRequested) return;
        var now = Environment.TickCount64;
        if (incidents.TryGetValue(engine, out var last) && now-last < 300000) return;
        incidents[engine] = now;
        Data.Log(engine + " · Se interrumpió el motor. Revisá Diagnóstico si vuelve a ocurrir.");
        try { Save(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException) { }
    }

    private void Notice(string text)
    {
        Data.Log(text);
        Save();
        if (Data.QuietGame && AjaxPersonal.Playing()) { deferred = true; return; }
        notify(text);
    }

    private async void Tick(object? sender, EventArgs args)
    {
        if (readFailed || lifetime.IsCancellationRequested) return;
        var now = DateTime.Now;
        try
        {
            var due = Data.Collect(now);
            if (due.Count != 0) Notice(string.Join("\n", due));
            if (working || now < retry) return;
            if (lastReview > now.AddMinutes(-1)) return;
            lastReview = now;
            if (!Data.Health && !Data.Weekly && !deferred && Data.Matches.Count==0 && Data.Watches.Count == 0) return;
            if (AjaxPersonal.Playing()) return;
            if (deferred) { notify("Tenés avisos pendientes en Personal."); deferred = false; }
            working = true;
            try
            {
                var ct = lifetime.Token;
                if (Data.Health && (Data.Samples.Count == 0 || Data.Samples[^1].At <= now.AddMinutes(-5)))
                    await SampleAsync(ct);
                if (web() && Data.Weekly && !Busy && Data.LastScan <= now.AddDays(-7))
                {
                    var report = await ScanAsync(ct);
                    ct.ThrowIfCancellationRequested();
                    Notice(report.Programs + "\n" + report.Drivers.Split('\n')[0]);
                    foreach (var app in report.Apps.Where(a => a.Automatic).ToList())
                    {
                        if (!Data.Weekly || Data.Mode != MaintenanceMode.Selected || AjaxPersonal.Playing() || Busy) break;
                        if (Data.Allowed.Contains(app.Id)) await InstallAsync(app, false, ct);
                    }
                }
                if (web() && Data.Matches.FirstOrDefault(m=>m.Checked<=DateTimeOffset.UtcNow.AddMinutes(
                    m.Kickoff is {} at && at<DateTimeOffset.UtcNow.AddHours(3) ? -15 : -120)) is {} match)
                {
                    MatchAlert current;
                    try { current=await match.RefreshAsync(ct); }
                    catch (Exception) when (!ct.IsCancellationRequested)
                    {
                        // Keep the last confirmed time and let other scheduled jobs continue.
                        current=match with {Checked=DateTimeOffset.UtcNow.AddMinutes(-105)};
                    }
                    var i=Data.Matches.IndexOf(match);
                    if (i>=0 && web() && !ct.IsCancellationRequested)
                    {
                        Data.Matches[i]=current;
                        if (match.Kickoff!=current.Kickoff) Notice("Actualización del partido · ESPN\n"+current.Display);
                        else Save();
                    }
                }
                if (web() && Data.Watches.FirstOrDefault(w => w.LastCheck <= now.AddHours(-6)) is { } watch)
                {
                    var result = await AjaxPersonal.WatchAsync(watch.Query, ct);
                    ct.ThrowIfCancellationRequested();
                    var index = Data.Watches.IndexOf(watch);
                    if (index < 0 || !web()) return;
                    Data.Watches[index] = watch with { LastCheck = now, Last = result ?? watch.Last };
                    if (result != null && watch.Last != result) Notice(watch.Query + "\n" + result);
                    else Save();
                }
            }
            finally { working = false; }
        }
        catch (Exception) when (!lifetime.IsCancellationRequested)
        {
            retry = now.AddMinutes(15);
        }
        catch (Exception) { }
    }

    internal async Task<string> SampleAsync(CancellationToken ct)
    {
        var cpu = await AjaxPersonal.CpuAsync(ct);
        var info = await HardwareDetector.DetectAsync(ct);
        var ram = HardwareDetector.RamSample().Free;
        var disk = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!).AvailableFreeSpace >> 20;
        var gpu = info.SelectedGpu;
        var video = gpu == null ? -1 : (await HardwareDetector.ReadMemoryAsync(gpu.Index,ct)).FreeMiB;
        ct.ThrowIfCancellationRequested();
        var last = Data.Samples.LastOrDefault();
        Data.Samples.Add(new(DateTime.Now,ram,video,disk,cpu));
        if (Data.Samples.Count > 288) Data.Samples.RemoveRange(0,Data.Samples.Count-288);
        var report = (cpu.HasValue ? $"CPU · {cpu:N1} %\n" : "") + $"RAM libre · {ram:N0} MiB\nVRAM libre · " + (video < 0 ? "sin lectura" : $"{video:N0} MiB") +
            $"\nDisco del sistema · {disk / 1024d:N1} GiB libres";
        if (last != null) report += $"\nCambio desde {last.At:dd/MM HH:mm} · RAM {ram-last.FreeRam:+0;-0;0} MiB" +
            (video < 0 || last.FreeVideo < 0 ? "" : $" · VRAM {video-last.FreeVideo:+0;-0;0} MiB");
        if (Data.Health && (cpu >= 95 && last?.Cpu >= 95 || ram < 2048 || video is >= 0 and < 512 || disk < 10240) && lastAlert < DateTime.Now.AddHours(-1))
        {
            lastAlert = DateTime.Now;
            Notice("Poco margen en el equipo\n" + report);
        }
        else Save();
        return report;
    }

    internal async Task<MaintenanceReport> ScanAsync(CancellationToken token)
    {
        if (!web()) throw new InvalidOperationException("Activá la búsqueda web para verificar las versiones.");
        if (Busy || AjaxPersonal.Playing()) throw new InvalidOperationException("Esperá a que termine la tarea o el juego.");
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token,lifetime.Token);
        Busy = true;
        try
        {
            Report = await AjaxMaintenance.ScanAsync(linked.Token);
            linked.Token.ThrowIfCancellationRequested();
            Data.LastScan = DateTime.Now;
            Data.Log(Report.Programs + " · " + Report.Drivers.Split('\n')[0]);
            Save();
            return Report;
        }
        finally { Busy = false; }
    }

    internal async Task<string> InstallAsync(AppUpgrade app, bool confirmed, CancellationToken ct)
    {
        if (!web() || Busy || Report?.Apps.Contains(app) != true) return "Volvé a comprobar los programas.";
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct,lifetime.Token);
        Busy = true;
        try
        {
            var result = await AjaxMaintenance.UpgradeAsync(app, Data, confirmed, linked.Token, web);
            if (!lifetime.IsCancellationRequested) Notice(result);
            return result;
        }
        finally { Busy = false; }
    }

    public void Dispose() { timer.Stop(); lifetime.Cancel(); }
}

public partial class MainWindow
{
    private PersonalHub? personal;
    private bool AjaxIdle => ajaxStart==null && !stoppingAjax && ajax is { Alive:true,Suspended:false } && mini?.IsResponding==false;
    private bool CanReleaseIdle => AjaxIdle || lightChat?.CanSuspend==true;

    private async Task YieldIdleAsync(CancellationToken ct)
    {
        if (hardware?.SelectedGpu is not {} gpu || runtime.ProcessesHealthy || !CanReleaseIdle) return;
        var minimum=runtime.Glimmer!=null ? GlimmerProfile.MinimumFreeMiB : GpuProfiles.MinimumFreeMiB(settings,gpu);
        var ram=GpuProfiles.MinimumRamMiB(settings.EngineMode,settings.ContextTokens);
        bool Short() => EngineResources.NeedsSpace(hardware.AvailableRamMiB,ram,hardware.SelectedGpu!.FreeMiB,minimum);
        if (!Short()) return;
        if (AjaxIdle && ajax is {} active)
        {
            await active.SuspendAsync();
            UpdateAssistant();
            hardware=await HardwareDetector.DetectAsync(ct);
            if (hardware.Problem!=null || hardware.SelectedGpu==null) throw new InvalidOperationException(hardware.Problem);
        }
        if (Short() && lightChat is { CanSuspend:true } light)
        {
            await light.SuspendIdleAsync();
            RefreshGromi();
            hardware=await HardwareDetector.DetectAsync(ct);
            if (hardware.Problem!=null || hardware.SelectedGpu==null) throw new InvalidOperationException(hardware.Problem);
        }
    }
    private EngineWorker[] Workers() =>
    [
        new("Ajax",ajax?.WorkerId), new("Gromi",lightChat?.WorkerId), new("Visión de Gromi",lightChat?.VisionId),
        new("Programación",runtime.ModelProcess), new("OpenCode",runtime.AgentProcess), new("Multimedia",visualPane.WorkerId)
    ];
    private PersonalHub Personal => personal ??= new(paths, message =>
    {
        if (personal?.Data.Reactions == true) motion?.Jump();
        tray?.ShowBalloonTip(7000, companion.Name, message[..Math.Min(220,message.Length)],
            System.Windows.Forms.ToolTipIcon.Info);
    }, () =>
    {
        if (mini != null) return companion.WebSearch;
        try { return !File.Exists(CompanionFile) || JsonSerializer.Deserialize<Companion>(File.ReadAllText(CompanionFile))?.WebSearch == true; }
        catch { return false; }
    }) { Workers=Workers };

    private void OpenPersonal(object sender, System.Windows.RoutedEventArgs args)
    {
        if (mini == null) ConfigureAssistant(false);
        mini?.ShowPersonal(this);
    }
}
