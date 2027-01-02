using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MiIALocal.Core;

internal sealed class AjaxMetrics
{
    private sealed record Snapshot(long Tick, long Ram, Dictionary<string, long> Apps);
    private Snapshot? previous;
    private (int Index, long Tick, long Used)? previousVideo;

    internal static bool Requested(string q) => Regex.IsMatch(q,
        @"\b(?:mis? discos?|espacio (?:libre|usado|disponible)|actividad de (?:mi )?(?:disco|red)|velocidad de (?:mi )?(?:red|internet)|trafico de (?:mi )?red|cuello de botella en mi (?:pc|equipo)|mi (?:gpu|procesador|placa de video|tarjeta grafica)|servicios de windows|temperatura (?:de |del )?(?:la |el )?(?:gpu|cpu|procesador)|(?:gpu|cpu) (?:temperatura|frecuencia|potencia))\b");

    public Task<string> ReportAsync(GpuInfo card, string prompt, CancellationToken ct) =>
        Task.Run(() => CollectAsync(card, AjaxContext.Normalize(prompt), ct), ct);

    private async Task<string> CollectAsync(GpuInfo card, string q, CancellationToken ct)
    {
        bool Has(string pattern) => Regex.IsMatch(q, @"\b(?:" + pattern + @")\b");
        var bottleneck = Has("cuello de botella|rendimiento de mi (pc|equipo)");
        var ram = bottleneck || Has("ram|memoria (?:fisica|libre)");
        var detail = Has("procesos?|programas?|aplicaciones|apps|quien|que (?:esta )?(?:consume|usa|ocupa)|desglose");
        var compare = Has("subieron|subio|aumento|aumentaron|cambio|cambios|anterior|ultima medicion|comparar|compara|crecieron");
        var video = Has("vram|memoria (?:de video|dedicada|grafica)");
        var cpu = bottleneck || Has("cpu|procesador");
        var gpu = bottleneck || Has("gpu|placa de video|tarjeta grafica");
        var network = Has("red|internet") && !q.Contains("busca");
        var disks = bottleneck || Has("discos?|almacenamiento|espacio (?:libre|usado|disponible)");
        ct.ThrowIfCancellationRequested();
        var compareRam = compare && (ram || !video && !gpu && !network && !disks && !cpu);
        var services = Has("servicios?");
        var processReport = services || (!compare && detail && !video && !gpu && !bottleneck) ||
            !(ram || video || cpu || gpu || network || disks || bottleneck || compare);
        var sampleRam = ram || compareRam || processReport;
        Dictionary<int, PcDiagnostics.Sample> processes = sampleRam || video && detail ? PcDiagnostics.Processes() : [];
        var memory = HardwareDetector.RamSample();
        var tick = Environment.TickCount64;
        var old = previous;
        if (sampleRam)
            previous = new Snapshot(tick, memory.Used, processes.Values.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Sum(p => p.Bytes), StringComparer.OrdinalIgnoreCase));
        if (processReport) return await PcDiagnostics.ReadForChatAsync(card, cpu, services, ct);

        var rows = new List<string>();
        if (ram || compareRam) rows.Add($"RAM usada {memory.Used:N0} MiB · libre {memory.Free:N0} MiB");
        if (compareRam)
        {
            if (old == null) rows.Add("Guardé la primera muestra de RAM de esta sesión. Volvé a preguntar para comparar.");
            else
            {
                rows.Add($"Cambio de RAM en {(tick - old.Tick) / 1000d:N0} s · {memory.Used-old.Ram:+0;-0;0} MiB");
                var growth = previous!.Apps.Select(p => (p.Key, Delta: (p.Value - old.Apps.GetValueOrDefault(p.Key)) / 1048576))
                    .Where(x => x.Delta >= 1).OrderByDescending(x => x.Delta).Take(5).ToList();
                rows.Add(growth.Count == 0 ? "No hubo aumentos de 1 MiB o más." : string.Join("\n",
                    growth.Select(g => $"{PcDiagnostics.Clean(g.Key)}  +{g.Delta:N0} MiB" + (old.Apps.ContainsKey(g.Key) ? "" : " (nuevo)"))));
                rows.Add("Agrupado por nombre. La memoria compartida puede figurar en varias aplicaciones.");
            }
        }

        var graphics = gpu || video ? GraphicsAsync(card, ct) : null;
        using var counters = new AjaxCounters();
        if (cpu)
        {
            counters.Add("cpu", @"\Processor(_Total)\% Processor Time");
            counters.Add("mhz", @"\Processor Information(_Total)\Processor Frequency");
        }
        if (video && detail) counters.Add("vram", @"\GPU Process Memory(*)\Dedicated Usage");
        if (disks)
        {
            counters.Add("read", @"\PhysicalDisk(_Total)\Disk Read Bytes/sec");
            counters.Add("write", @"\PhysicalDisk(_Total)\Disk Write Bytes/sec");
        }
        if (network)
        {
            counters.Add("in", @"\Network Interface(*)\Bytes Received/sec");
            counters.Add("out", @"\Network Interface(*)\Bytes Sent/sec");
        }
        await counters.SampleAsync(ct);
        double? Value(string key) => counters.Read(key) is { Count: > 0 } samples ? samples.Sum(x => x.Number) : null;
        string Rate(string key) => Value(key) is double n ? $"{n / 1048576:N2} MiB/s" : "sin dato";
        var cpuLoad = Value("cpu");
        if (cpu)
        {
            rows.Add((cpuLoad is double load ? $"CPU {load:N1} %" : "CPU sin dato") +
                (Value("mhz") is double mhz ? $" · frecuencia informada {mhz:N0} MHz" : ""));
            if (Has("temperatura|grados|potencia|watts|consumo electrico"))
                rows.Add("No tengo una lectura directa de temperatura o potencia de la CPU en este equipo.");
        }
        var info = graphics == null ? null : await graphics;
        if (graphics != null)
        {
            if (info != null)
            {
                rows.Add($"VRAM usada {info.Used:N0} MiB · libre {info.Free:N0} MiB");
                if (compare && video)
                    rows.Add(previousVideo is { } prior && prior.Index == card.Index
                        ? $"Cambio de VRAM en {(tick - prior.Tick) / 1000d:N0} s · {info.Used-prior.Used:+0;-0;0} MiB"
                        : "Guardé la primera muestra de VRAM. Volvé a preguntar para comparar.");
                previousVideo = (card.Index, tick, info.Used);
                if (gpu) rows.Add($"{card.Name} · {info.Sensors}");
            }
            else rows.Add("No se pudo consultar la GPU.");
            if (detail && video)
            {
                var items = counters.Read("vram").Select(s => (Pid: Pid(s.Instance), s.Number))
                    .Where(x => processes.ContainsKey(x.Pid)).GroupBy(x => processes[x.Pid].Name)
                    .Select(g => (Name: PcDiagnostics.Clean(g.Key), MiB: g.Sum(x => x.Number) / 1048576))
                    .Where(g => g.MiB >= 1).OrderByDescending(g => g.MiB).Take(8).ToList();
                rows.Add(items.Count == 0 ? "Windows no informó la VRAM por proceso." :
                    "Memoria dedicada por aplicación (todos los adaptadores)\n" +
                    string.Join("\n", items.Select(x => $"{x.Name}  {x.MiB:N0} MiB")) +
                    "\nLas asignaciones compartidas pueden contarse varias veces.");
            }
        }
        if (network) rows.Add($"Red · recepción {Rate("in")} · envío {Rate("out")}\nTráfico local de interfaces, no velocidad máxima de internet.");
        if (disks)
        {
            rows.Add($"Discos · lectura {Rate("read")} · escritura {Rate("write")}");
            foreach (var disk in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
                try { if (disk.IsReady) rows.Add($"{disk.Name}  {disk.AvailableFreeSpace / 1073741824d:N1} GiB libres de {disk.TotalSize / 1073741824d:N1} GiB"); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        if (bottleneck)
        {
            var warnings = new List<string>();
            if (memory.Free < 2048) warnings.Add("Queda poca RAM. Revisá las aplicaciones que más memoria usan.");
            if (info?.Free < 1024) warnings.Add("Queda poca VRAM. Evitá cargar otro modelo.");
            if (cpuLoad >= 90) warnings.Add("CPU muy ocupada. Revisá los procesos principales.");
            if (info?.Load >= 95) warnings.Add("GPU muy ocupada. Compará los FPS con menos carga gráfica.");
            rows.Add(warnings.Count == 0 ? "No detecté saturación clara en los datos disponibles." : string.Join("\n", warnings));
            rows.Add("Una muestra breve no confirma un cuello de botella. Repetí la medición durante el problema.");
        }
        return string.Join("\n", rows);
    }

    internal static int Pid(string instance) =>
        int.TryParse(Regex.Match(instance, @"^pid_(\d+)_", RegexOptions.IgnoreCase).Groups[1].Value, out var id) ? id : -1;

    internal sealed record Graphics(long Used, long Free, double? Load, string Sensors);
    internal static Graphics? Parse(string output)
    {
        var fields = output.Trim().Split(',', StringSplitOptions.TrimEntries);
        if (fields.Length != 6 || !long.TryParse(fields[0], out var used) || !long.TryParse(fields[1], out var free)) return null;
        double? Read(int i) => double.TryParse(fields[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var n) &&
            double.IsFinite(n) && n >= 0 ? n : null;
        var values = new List<string>();
        if (Read(2) is double load) values.Add($"{load:N0} %");
        if (Read(3) is double temp) values.Add($"{temp:N0} °C");
        if (Read(4) is double mhz) values.Add($"{mhz:N0} MHz");
        if (Read(5) is double watts) values.Add($"{watts:N1} W");
        return new(used, free, Read(2), values.Count == 0 ? "sensores sin datos" : string.Join(" · ", values));
    }

    private static async Task<Graphics?> GraphicsAsync(GpuInfo card, CancellationToken ct)
    {
        if (AmdEdition.Enabled)
        {
            try
            {
                var v = await HardwareDetector.ReadMemoryAsync(card.Index, ct);
                return new(v.UsedMiB, v.FreeMiB, null, "Vulkan · sin sensores de temperatura ni potencia");
            }
            catch (IOException) { return null; }
        }
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(3000);
        try
        {
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe"))
            {
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true,
                ArgumentList = { $"--id={card.Index}", "--query-gpu=memory.used,memory.free,utilization.gpu,temperature.gpu,clocks.current.graphics,power.draw", "--format=csv,noheader,nounits" }
            };
            using var process = Process.Start(start);
            if (process == null) return null;
            var output = process.StandardOutput.ReadToEndAsync(limit.Token);
            try { await process.WaitForExitAsync(limit.Token); }
            catch (OperationCanceledException) { if (!process.HasExited) process.Kill(); throw; }
            return process.ExitCode == 0 ? Parse(await output) : null;
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is IOException or System.ComponentModel.Win32Exception or InvalidOperationException or OperationCanceledException)
        { return null; }
    }
}
