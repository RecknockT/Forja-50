using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace MiIALocal.Core;

public sealed record GpuInfo(int Index, string Name, long TotalMiB, long FreeMiB, string Driver, string Uuid = "")
{
    public bool IsRtx3090 => Name == "NVIDIA GeForce RTX 3090";
    public bool IsRtx4080 => Name == "NVIDIA GeForce RTX 4080";
    public bool IsRtx50 => Name is "NVIDIA GeForce RTX 5080" or "NVIDIA GeForce RTX 5070 Ti";
    public bool IsSupported => AmdEdition.Enabled ? AmdEdition.Matches(Name, TotalMiB) : IsRtx50 || IsRtx4080 || IsRtx3090;
    public bool HasRequiredMemory => AmdEdition.Enabled ? AmdEdition.Matches(Name, TotalMiB) : TotalMiB >= (IsRtx3090 ? 23000 : 15000);
    public string Profile => Name switch { "NVIDIA GeForce RTX 4080" => "RTX 4080 · escritorio · 16 GB · experimental", "NVIDIA GeForce RTX 5080" => "RTX 5080 · escritorio · 16 GB", "NVIDIA GeForce RTX 5070 Ti" => "RTX 5070 Ti · escritorio · 16 GB", "NVIDIA GeForce RTX 3090" => "RTX 3090 · escritorio · 24 GB", _ => Name };
}
public sealed record HardwareReport(IReadOnlyList<GpuInfo> Gpus, double RamGiB)
{
    public double InstalledRamGiB { get; init; } = RamGiB;
    public bool Has64GB => InstalledRamGiB >= 64 || RamGiB >= 62;
    public long AvailableRamMiB { get; init; }
    public GpuInfo? SelectedGpu => Gpus.FirstOrDefault(g => g.IsSupported && g.HasRequiredMemory);
    public string? Problem => SelectedGpu is null ? AmdEdition.Enabled ? AmdEdition.Requirement : "Requiere RTX 4080, 5070 Ti o 5080 de escritorio (16 GB) o RTX 3090 (24 GB). No admite variantes Laptop ni otras placas." : RamGiB < 30 ? "Este perfil requiere 32 GB de RAM instalados." : null;
}

public sealed record GpuMemorySample(long TotalMiB, long UsedMiB, long FreeMiB)
{
    public double UsedPercent => TotalMiB > 0 ? 100d * UsedMiB / TotalMiB : 0;
}

public static class HardwareDetector
{
    public static string MemoryReading(GpuInfo gpu, GpuMemorySample sample, (long Used, long Free) ram, DateTimeOffset at,
        GpuMemorySample? before = null) =>
        $"[Forja · medición local al enviar {at:yyyy-MM-dd HH:mm:ss zzz}]\n" +
        $"{gpu.Profile} (nvidia-smi, adaptador completo). VRAM en MiB: {sample.UsedMiB} en uso, {sample.FreeMiB} libres, {sample.TotalMiB} totales.\n" +
        $"RAM física del equipo en MiB (Windows): {ram.Used} en uso, {ram.Free} libres, {ram.Used + ram.Free} totales. " +
        FormattableString.Invariant($"En GiB (1024 MiB): {sample.UsedMiB / 1024d:F2} en uso, {sample.FreeMiB / 1024d:F2} libres, {sample.TotalMiB / 1024d:F2} totales de VRAM. ") +
        "No se midió consumo por proceso. " +
        (before?.TotalMiB == sample.TotalMiB
            ? $"Antes de iniciar la IA local había {before.UsedMiB} MiB en uso y {before.FreeMiB} MiB libres. Cambio en toda la placa: uso {sample.UsedMiB - before.UsedMiB:+0;-0;0} MiB, margen libre {sample.FreeMiB - before.FreeMiB:+0;-0;0} MiB. Incluye otras aplicaciones. Usá estas cifras sin restar libre de total, hay memoria reservada."
            : "Sin referencia previa al inicio.") +
        "\nEn consultas breves usá hasta tres frases en español, sin ofrecer más tareas al final. Para explicar un consumo alto compará el margen antes y después en MiB. Estas muestras aisladas no permiten confirmar ni descartar fugas o picos. Las superficies compartidas pueden figurar en varios contadores por proceso de Windows, incluido DWM. Aquí nvidia-smi solo midió el total del adaptador. Solo pedí un desglose al sistema si solicitan expresamente medir procesos.";

    public static GpuMemorySample ParseMemory(string output)
    {
        var values = output.Trim().Split(',', StringSplitOptions.TrimEntries);
        if (values.Length != 3 || !long.TryParse(values[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var total)
            || !long.TryParse(values[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var used)
            || !long.TryParse(values[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var free)
            || total <= 0 || used < 0 || free < 0 || used > total || free > total || used + free > total)
            throw new InvalidDataException("NVIDIA no devolvió una medición válida de VRAM.");
        return new(total, used, free);
    }
    public static async Task<GpuMemorySample> ReadMemoryAsync(int index, CancellationToken ct)
    {
        if (index < 0) throw new ArgumentOutOfRangeException(nameof(index));
        if (AmdEdition.Enabled)
        {
            var card = AmdEdition.Enumerate().SingleOrDefault(c => c.Index == index) ?? throw new IOException(AmdEdition.Requirement);
            return await AmdEdition.ReadAsync(card, ct);
        }
        var start = new ProcessStartInfo("nvidia-smi") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { "--id=" + index.ToString(CultureInfo.InvariantCulture), "--query-gpu=memory.total,memory.used,memory.free", "--format=csv,noheader,nounits" }) start.ArgumentList.Add(arg);
        try
        {
            using var process = Process.Start(start) ?? throw new IOException("No se pudo consultar la VRAM.");
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct); deadline.CancelAfter(TimeSpan.FromSeconds(8));
            var output = process.StandardOutput.ReadToEndAsync(deadline.Token); var error = process.StandardError.ReadToEndAsync(deadline.Token);
            try { await process.WaitForExitAsync(deadline.Token); }
            catch { if (!process.HasExited) process.Kill(true); throw; }
            if (process.ExitCode != 0) throw new IOException("NVIDIA no pudo informar la VRAM. " + await error);
            return ParseMemory(await output);
        }
        catch (System.ComponentModel.Win32Exception ex) { throw new IOException("No se encontró la herramienta de NVIDIA para consultar la VRAM.", ex); }
    }
    public static IReadOnlyList<GpuInfo> ParseGpus(string output)
    {
        var gpus = new List<GpuInfo>();
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var c = line.Split(',', StringSplitOptions.TrimEntries);
            if (c.Length is not (5 or 6) || !int.TryParse(c[0], out var i) || !long.TryParse(c[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var total) || !long.TryParse(c[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var free)) continue;
            gpus.Add(new(i, c[1], total, free, c[4], c.Length == 6 ? c[5] : ""));
        }
        return gpus;
    }
    public static async Task<HardwareReport> DetectAsync(CancellationToken ct)
    {
        if (AmdEdition.Enabled)
        {
            ct.ThrowIfCancellationRequested();
            var cards = AmdEdition.Enumerate();
            if (cards.Count == 1)
            {
                try { cards[0] = cards[0] with { FreeMiB = (await AmdEdition.ReadAsync(cards[0], ct)).FreeMiB }; }
                catch (IOException) { } // Sin lectura se usa CPU, sin reservar VRAM a ciegas.
            }
            var ram = RamSample();
            return new(cards, (ram.Used + ram.Free) / 1024d) { AvailableRamMiB = ram.Free };
        }
        var psi = new ProcessStartInfo("nvidia-smi") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        psi.ArgumentList.Add("--query-gpu=index,name,memory.total,memory.free,driver_version,uuid");
        psi.ArgumentList.Add("--format=csv,noheader,nounits");
        try
        {
            using var p = Process.Start(psi) ?? throw new IOException("No se pudo consultar la placa.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(15));
            var stdout = p.StandardOutput.ReadToEndAsync(timeout.Token); var stderr = p.StandardError.ReadToEndAsync(timeout.Token);
            try { await p.WaitForExitAsync(timeout.Token); }
            catch { if (!p.HasExited) p.Kill(true); throw; }
            if (p.ExitCode != 0) throw new IOException("NVIDIA no pudo informar la placa. Revisá el driver. " + await stderr);
            var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
            if (!GlobalMemoryStatusEx(ref memory)) throw new IOException("No se pudo consultar la memoria de Windows.");
            return new(ParseGpus(await stdout), memory.TotalPhysical / 1073741824d)
            {
                InstalledRamGiB = GetPhysicallyInstalledSystemMemory(out var kib) ? kib / 1048576d : memory.TotalPhysical / 1073741824d,
                AvailableRamMiB = (long)(memory.AvailablePhysical / (1024 * 1024))
            };
        }
        catch (System.ComponentModel.Win32Exception ex) { throw new IOException("No se encontró nvidia-smi. Instalá el controlador oficial de NVIDIA antes de preparar la IA.", ex); }
    }
    internal static (long FreeRam, long FreeCommit) AvailableMemoryMiB()
    {
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (!GlobalMemoryStatusEx(ref memory)) throw new IOException("Windows no informó la memoria disponible.");
        return ((long)(memory.AvailablePhysical >> 20), (long)(memory.AvailablePageFile >> 20));
    }
    public static (long Used, long Free) RamSample()
    {
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (!GlobalMemoryStatusEx(ref memory)) throw new IOException("Windows no informó la RAM.");
        return ((long)((memory.TotalPhysical - memory.AvailablePhysical) >> 20), (long)(memory.AvailablePhysical >> 20));
    }
    [DllImport("kernel32.dll")] private static extern bool GetPhysicallyInstalledSystemMemory(out ulong kib);
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus { public uint Length, Load; public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, Extended; }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
