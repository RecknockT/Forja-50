using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MiIALocal.Core;

public sealed class PcDiagnostics
{
    private readonly object gate = new();
    private Task<string>? pending;

    // Share concurrent requests only. Never reuse an old measurement on a later turn.
    public Task<string> ReadAsync(GpuInfo? gpu, CancellationToken ct)
    {
        lock (gate)
        {
            if (pending is not { IsCompleted: false })
                pending = Task.Run(() => CollectAsync(gpu, ct), ct);
            return pending.WaitAsync(ct);
        }
    }

    internal static Task<string> ReadForChatAsync(GpuInfo gpu, bool byCpu, bool services, CancellationToken ct) =>
        Task.Run(() => CollectAsync(gpu, ct, true, byCpu, services), ct);

    private static async Task<string> CollectAsync(GpuInfo? gpu, CancellationToken ct, bool chat = false, bool byCpu = false, bool showServices = false)
    {
        var services = !chat || showServices ? Task.Run(Services, ct) : null;
        var video = VideoAsync(gpu, ct);
        var first = Processes();
        var timer = Stopwatch.StartNew();
        await Task.Delay(350, ct);
        var last = Processes();
        var elapsed = timer.Elapsed.TotalMilliseconds * Environment.ProcessorCount;
        var ram = HardwareDetector.RamSample();
        var names = services == null ? null : await services;
        var groups = last.Values.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Select(group =>
        {
            var cpu = group.Select(p => first.TryGetValue(p.Id, out var old) && old.Name == p.Name
                && old.Cpu is double start && p.Cpu is double end && end >= start ? (end-start)*100/elapsed : (double?)null)
                .Where(x => x.HasValue).ToArray();
            return new { Name = group.Key, Count = group.Count(), Ram = group.Sum(p => p.Bytes) / 1048576,
                Cpu = cpu.Length == 0 ? null : cpu.Sum(), Items = group.ToArray() };
        }).ToArray();
        if (chat)
        {
            var sorted = byCpu ? groups.OrderByDescending(g => g.Cpu).ThenByDescending(g => g.Ram) :
                groups.OrderByDescending(g => g.Ram);
            var rows = new List<string> { $"Procesos principales por {(byCpu ? "CPU" : "RAM")} · {DateTime.Now:HH:mm:ss}" };
            foreach (var g in sorted.Where(g => !showServices || g.Items.Any(p => names!.Contains(p.Id))).Take(8))
            {
                var cpu = g.Cpu is double value ? $"{value:0.0} %" : "s/d";
                var count = g.Count == 1 ? "" : $" ×{g.Count}";
                rows.Add($"{Clean(g.Name)}{count} · {cpu} · {g.Ram:N0} MiB");
                if (showServices) rows.Add(string.Join(", ", g.Items.SelectMany(p => names![p.Id]).Distinct().Take(4).Select(Clean)));
            }
            if (rows.Count == 1) rows.Add("No se pudieron consultar los servicios.");
            rows.Add($"RAM usada {ram.Used:N0} MiB · libre {ram.Free:N0} MiB\n{await video}");
            rows.Add("Muestra breve. La RAM por proceso puede incluir memoria compartida.");
            return string.Join("\n", rows);
        }
        if (names == null) throw new InvalidOperationException();
        var top = groups.OrderByDescending(g => g.Ram).Take(18)
            .Union(groups.Where(g => g.Cpu > 0).OrderByDescending(g => g.Cpu).Take(8));
        var lines = new List<string>
        {
            $"RAM física usada/libre (MiB) {ram.Used}/{ram.Free}. {await video}",
            "Procesos principales agrupados (nombre × instancias, WS MiB compartible, % CPU total en muestra breve, servicios asociados). ? = sin dato."
        };
        foreach (var g in top)
        {
            var linked = g.Items.OrderByDescending(p => p.Bytes).SelectMany(p => names[p.Id]).Take(9).ToArray();
            lines.Add($"{Clean(g.Name)} ×{g.Count} {g.Ram} {g.Cpu?.ToString("F1") ?? "?"}% " +
                string.Join(",", linked.Take(8).Select(Clean)) + (linked.Length > 8 ? "…" : ""));
        }
        if (names.Count == 0) lines.Add("Servicios no disponibles.");
        return string.Join("\n", lines);
    }

    internal static string Clean(string name) => new(name.Where(c => char.IsLetterOrDigit(c) || " ._-".Contains(c)).Take(60).ToArray());
    internal sealed record Sample(int Id, string Name, long Bytes, double? Cpu);

    internal static Dictionary<int, Sample> Processes()
    {
        var result = new Dictionary<int, Sample>();
        foreach (var p in Process.GetProcesses())
        using (p)
        {
            try
            {
                if (p.Id == 0) continue;
                double? cpu = null;
                try { cpu = p.TotalProcessorTime.TotalMilliseconds; }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
                result[p.Id] = new(p.Id, p.ProcessName, p.WorkingSet64, cpu);
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
        }
        return result;
    }

    private static async Task<string> VideoAsync(GpuInfo? gpu, CancellationToken ct)
    {
        if (gpu != null)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(2000);
            try
            {
                var v = await HardwareDetector.ReadMemoryAsync(gpu.Index, timeout.Token);
                return $"VRAM global usada/libre/total (MiB) {v.UsedMiB}/{v.FreeMiB}/{v.TotalMiB}. Sin desglose por proceso.";
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or TimeoutException or OperationCanceledException)
            { ct.ThrowIfCancellationRequested(); }
        }
        return "VRAM sin dato.";
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Entry
    {
        public IntPtr Name, DisplayName;
        public int Type, State, Controls, ExitCode, ServiceCode, Checkpoint, WaitHint, Pid, Flags;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenSCManager(string? machine, string? database, int access);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumServicesStatusEx(IntPtr manager, int level, int type, int state,
        IntPtr buffer, int size, out int needed, out int count, IntPtr resume, string? group);
    [DllImport("advapi32.dll")]
    private static extern bool CloseServiceHandle(IntPtr handle);

    private static ILookup<int, string> Services()
    {
        var list = new List<(int Id, string Name)>();
        var manager = OpenSCManager(null, null, 4); // SC_MANAGER_ENUMERATE_SERVICE
        if (manager != IntPtr.Zero)
        {
            const int size = 256 * 1024;
            var buffer = IntPtr.Zero;
            try
            {
                buffer = Marshal.AllocHGlobal(size);
                if (EnumServicesStatusEx(manager, 0, 0x30, 1, buffer, size, out _, out var count, IntPtr.Zero, null))
                    for (int i = 0; i < count; i++)
                    {
                        var item = Marshal.PtrToStructure<Entry>(buffer + i * Marshal.SizeOf<Entry>());
                        if (item.Pid > 0 && Marshal.PtrToStringUni(item.Name) is string name) list.Add((item.Pid, name));
                    }
            }
            finally { Marshal.FreeHGlobal(buffer); CloseServiceHandle(manager); }
        }
        return list.ToLookup(p => p.Id, p => p.Name);
    }
}
