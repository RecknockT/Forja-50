using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace MiIALocal.Core;

internal sealed class FrameBudget
{
    internal double Reference { get; private set; }
    internal int Limit { get; private set; } = 180;
    private int idle, stable, slow;

    internal void Reset() { Reference = 0; Limit = 180; idle = stable = slow = 0; }

    internal void Sample(double fps, bool responding)
    {
        if (!double.IsFinite(fps) || fps < 1) { Reset(); return; }
        if (!responding)
        {
            stable = slow = 0;
            // Let buffered frames from the last reply drain before updating the reference.
            if (++idle <= 2) return;
            Reference = Reference == 0 ? fps : Reference * .65 + fps * .35;
            if (idle >= 4) Limit = 210;
            return;
        }
        idle = 0;
        if (Reference == 0) return;
        var ratio = fps / Reference;
        if (ratio >= .98) slow = 0;
        if (ratio < .98)
        {
            // React immediately at the target. Filter isolated dips in the warning band.
            if (ratio <= .95 || ++slow >= 2)
            {
                Limit = Math.Max(135, Limit - (ratio <= .95 ? 80 : 40));
                slow = 0;
            }
            stable = 0;
        }
        else if (ratio >= .99 && ++stable >= 4)
        {
            Limit = Math.Min(350, Limit + 45);
            stable = 0;
        }
        else if (ratio < .99) stable = 0;
    }

    internal static uint ForProcessors(int rate, int processors) =>
        (uint)Math.Clamp(rate * 16 / Math.Max(1, processors), 1, 350);
}

internal sealed class GromiFrames : IAsyncDisposable
{
    internal static readonly DownloadAsset Tool = new("gromi-presentmon", "PresentMon 2.6.1",
        "https://github.com/GameTechDev/PresentMon/releases/download/v2.6.1/PresentMon-2.6.1-x64.exe",
        "809c339627136cb618b1c702a330045614d90bed42a9a4c74f0d817d8142845a", "PresentMon-2.6.1-x64.exe", 980320);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint id);
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
    private static int Foreground()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var id);
        return (int)id;
    }

    internal static int Game()
    {
        var matches = Process.GetProcessesByName("cod");
        try
        {
            if (matches.Length > 0) return matches[0].Id;
        }
        finally { foreach (var p in matches) p.Dispose(); }
        // Windows identifies exclusive full-screen Direct3D games.
        return SHQueryUserNotificationState(out var state) == 0 && state == 3 ? Foreground() : 0;
    }

    private readonly CancellationTokenSource stop = new();
    private readonly FrameBudget budget = new();
    private readonly Task reader;
    private readonly OwnedProcess server;
    private readonly int game;
    private long last;
    private volatile uint applied;
    internal volatile bool Responding;
    internal uint Limit => applied;
    internal bool Measuring
    {
        get { lock (budget) return Environment.TickCount64 - last < 2600 && budget.Reference > 0; }
    }

    internal GromiFrames(OwnedProcess server, string? tool, int game)
    {
        this.server = server;
        this.game = game;
        Apply();
        reader = tool == null ? Task.CompletedTask : ReadAsync(tool, stop.Token);
    }

    private OwnedProcess? visual;
    internal void Attach(OwnedProcess? process)
    {
        lock (budget)
        {
            process?.SetCpuLimit(applied);
            visual = process;
        }
    }

    private void Apply()
    {
        var next = FrameBudget.ForProcessors(budget.Limit, Environment.ProcessorCount);
        if (next == applied) return;
        server.SetCpuLimit(next);
        if (visual is { HasExited: false }) visual.SetCpuLimit(next);
        applied = next;
    }

    internal void CheckSignal()
    {
        lock (budget)
        {
            if (Environment.TickCount64 - last > 2600 || Foreground() != game)
            {
                budget.Reset();
                Apply();
            }
        }
    }

    private async Task ReadAsync(string path, CancellationToken ct)
    {
        var session = "ForjaGromi"+Guid.NewGuid().ToString("N");
        using var monitor = new Process { StartInfo = new(path) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true } };
        foreach (var a in new[] { "--process_id", game.ToString(CultureInfo.InvariantCulture), "--output_stdout",
            "--no_console_stats", "--no_track_input", "--no_track_display", "--no_track_gpu",
            "--terminate_on_proc_exit", "--session_name", session })
            monitor.StartInfo.ArgumentList.Add(a);
        try
        {
            if (!monitor.Start()) return;
            monitor.BeginErrorReadLine();
            var output = monitor.StandardOutput;
            var header = (await output.ReadLineAsync(ct))?.Split(',');
            if (header == null) return;
            int index = Array.IndexOf(header, "MsBetweenPresents");
            if (index < 0) return;
            var sums = new Dictionary<string, (double Ms, int Frames)>();
            while (await output.ReadLineAsync(ct) is { } line)
            {
                var fields = line.Split(',');
                if (fields.Length <= Math.Max(2, index) || !double.TryParse(fields[index], NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double ms) || !(ms > 0)) continue;
                var chain = fields[2];
                var sum = sums.GetValueOrDefault(chain);
                sums[chain] = (sum.Ms + ms, sum.Frames + 1);
                if (sum.Ms + ms < 750) continue;
                var primary = sums.Values.MaxBy(x => x.Frames);
                sums.Clear();
                lock (budget)
                {
                    last = Environment.TickCount64;
                    if (Foreground() != game) budget.Reset();
                    else budget.Sample(1000 * primary.Frames / primary.Ms, Responding);
                    Apply();
                }
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or OperationCanceledException or System.ComponentModel.Win32Exception) { }
        finally
        {
            try
            {
                if (!monitor.HasExited)
                {
                    using var end = Process.Start(new ProcessStartInfo(path) {
                        UseShellExecute = false, CreateNoWindow = true,
                        ArgumentList = { "--session_name", session, "--terminate_existing_session" }
                    });
                    if (end != null) await end.WaitForExitAsync();
                    if (!monitor.WaitForExit(1500)) monitor.Kill();
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
    }

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        await reader;
        stop.Dispose();
    }
}
