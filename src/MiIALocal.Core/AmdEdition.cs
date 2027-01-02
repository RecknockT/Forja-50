using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace MiIALocal.Core;

public static class AmdEdition
{
#if FORJA_AMD
    public static bool Enabled => true;
#else
    public static bool Enabled => false;
#endif
    public const string Requirement = "Se requiere una Radeon RX 5700 XT, RX 9060 o RX 9060 XT de escritorio con controlador Vulkan.";
    private const string Archive = "llama-b13895-bin-win-vulkan-x64.zip";
    internal static readonly DownloadAsset Vulkan = new("llama-vulkan-b13895", "llama.cpp b13895 · Vulkan",
        "https://github.com/ggml-org/llama.cpp/releases/download/b13895/" + Archive,
        "6ac73346eb5f5f1b561ea5e15e33f1db6199ea00d85c093d8ba399024a752c40", Archive, 31271768);
    internal static DownloadAsset Engine => Enabled ? Vulkan : InklingProfile.Engine;
    internal static DownloadAsset[] Components => Enabled ? [Vulkan] : [InklingProfile.Engine, InklingProfile.Cuda];
    internal static string Server(AppPaths paths) => Path.Combine(paths.Runtime, Engine.Id, "llama-server.exe");
    private static string Model(string name) => Regex.Match(name.Trim(),
        @"^(?:AMD )?Radeon(?:\(TM\))? RX (5700 XT|9060|9060 XT)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
        .Groups[1].Value.ToUpperInvariant();
    internal static bool Matches(string name, long total) => Model(name) switch
    {
        "5700 XT" or "9060" => total is >= 7680 and <= 8448,
        "9060 XT" => total is >= 7680 and <= 8448 or >= 15360 and <= 16896,
        _ => false
    };

    // El índice de DXGI no necesariamente coincide con el orden de dispositivos de llama.cpp.
    internal static string Device(string output, GpuInfo card)
    {
        var devices = Regex.Matches(output, @"(?m)^[ \t]*(Vulkan\d+): (.+?) \((\d+) MiB, [^\r\n]*\)\s*$")
            .Where(m => long.TryParse(m.Groups[3].Value, out var size) && Matches(m.Groups[2].Value, size) &&
                Model(m.Groups[2].Value) == Model(card.Name) && Math.Abs(card.TotalMiB - size) <= 1024).ToList();
        return devices.Count == 1 ? devices[0].Groups[1].Value :
            throw new IOException($"Vulkan no identificó una única {card.Name}. Revisá el controlador de AMD.");
    }

    internal static async Task<string> DeviceAsync(string server, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var p = Process.Start(new ProcessStartInfo(server, "--list-devices")
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(server)!,
            RedirectStandardOutput = true, RedirectStandardError = true
        }) ?? throw new IOException("No se pudo iniciar la consulta Vulkan.");
        var output = p.StandardOutput.ReadToEndAsync(timeout.Token);
        var errors = p.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await p.WaitForExitAsync(timeout.Token);
            var list = await output + "\n" + await errors;
            var card = Enumerate().SingleOrDefault() ?? throw new IOException(Requirement);
            return p.ExitCode == 0 ? Device(list, card) : throw new IOException("Falló la consulta de dispositivos Vulkan.");
        }
        catch (OperationCanceledException)
        {
            if (!p.HasExited) p.Kill();
            ct.ThrowIfCancellationRequested();
            throw new TimeoutException("Vulkan no respondió.");
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Description
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name;
        public uint Vendor, Device, Subsystem, Revision;
        public nuint Dedicated, SystemMemory, Shared;
        public uint Low, High, Flags;
    }
    [DllImport("dxgi.dll", ExactSpelling = true)]
    private static extern int CreateDXGIFactory1(in Guid iid, out IntPtr factory);
    private delegate int EnumAdapters1(IntPtr factory, uint index, out IntPtr adapter);
    private delegate int GetDesc1(IntPtr adapter, out Description desc);
    private static T Method<T>(IntPtr instance, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size));

    internal static List<GpuInfo> Enumerate()
    {
        var cards = new List<GpuInfo>();
        if (CreateDXGIFactory1(new Guid("770aae78-f26f-4dba-a829-253c83d1b387"), out var factory) < 0)
            throw new IOException("No se pudo consultar DXGI.");
        try
        {
            var enumerate = Method<EnumAdapters1>(factory, 12);
            for (uint index = 0; index < 64; index++)
            {
                int hr = enumerate(factory, index, out var adapter);
                if (hr == unchecked((int)0x887A0002)) break;
                if (hr < 0) throw new IOException("Error al enumerar las placas de Windows.");
                try
                {
                    if (Method<GetDesc1>(adapter, 10)(adapter, out var desc) < 0 || desc.Vendor != 0x1002 || (desc.Flags & 2) != 0) continue;
                    long total = (long)(desc.Dedicated >> 20);
                    if (Matches(desc.Name, total))
                        cards.Add(new(0, desc.Name.Trim(), total, 0, "DXGI", $"luid_0x{desc.High:x8}_0x{desc.Low:x8}"));
                }
                finally { Marshal.Release(adapter); }
            }
        }
        finally { Marshal.Release(factory); }
        if (cards.Count > 1) throw new IOException("Se detectaron varias Radeon compatibles. El perfil experimental admite una sola.");
        return cards;
    }

    internal static GpuMemorySample Usage(GpuInfo card, IEnumerable<(string Instance, double Number)> rows)
    {
        var samples = rows.Where(r => r.Instance.StartsWith(card.Uuid + "_phys_", StringComparison.OrdinalIgnoreCase)).ToList();
        if (samples.Count == 0 || samples.Any(row => !double.IsFinite(row.Number) || row.Number < 0))
            throw new IOException("Windows no informó un uso válido de memoria dedicada de la Radeon.");
        var used = (long)Math.Min(card.TotalMiB, Math.Ceiling(samples.Sum(x => x.Number) / 1048576d));
        return new(card.TotalMiB, used, card.TotalMiB - used);
    }

    internal static async Task<GpuMemorySample> ReadAsync(GpuInfo card, CancellationToken ct)
    {
        using var counters = new AjaxCounters();
        counters.Add("adapter", @"\GPU Adapter Memory(*)\Dedicated Usage");
        await counters.SampleAsync(ct).ConfigureAwait(false);
        return Usage(card, counters.Read("adapter"));
    }
}
