using System.Runtime.InteropServices;

namespace MiIALocal.Core;

// Contadores de Windows bajo demanda. Usar nombres ingleses incluso en Windows en español.
internal sealed class AjaxCounters : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Value { public uint Status; public double Number; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Item { public IntPtr Name; public Value Value; }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQueryW(string? source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint size, out uint count, IntPtr data);
    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);

    private readonly IntPtr query;
    private readonly Dictionary<string, IntPtr> counters = [];
    public AjaxCounters()
    {
        if (OperatingSystem.IsWindows() && PdhOpenQueryW(null, IntPtr.Zero, out var handle) == 0) query = handle;
    }
    public void Add(string key, string path)
    {
        if (query != IntPtr.Zero && PdhAddEnglishCounterW(query, path, IntPtr.Zero, out var c) == 0) counters[key] = c;
    }
    public async Task SampleAsync(CancellationToken ct)
    {
        if (counters.Count == 0) return;
        PdhCollectQueryData(query);
        await Task.Delay(500, ct);
        if (PdhCollectQueryData(query) != 0) counters.Clear();
    }
    public List<(string Instance, double Number)> Read(string key)
    {
        const uint format = 0x200 | 0x8000; // PDH_FMT_DOUBLE | PDH_FMT_NOCAP100
        List<(string, double)> values = [];
        if (!counters.TryGetValue(key, out var counter)) return values;
        uint size = 0;
        PdhGetFormattedCounterArrayW(counter, format, ref size, out _, IntPtr.Zero);
        if (size is 0 or > 4194304) return values;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            int stride = Marshal.SizeOf<Item>();
            if (PdhGetFormattedCounterArrayW(counter, format, ref size, out var count, buffer) != 0 || count > size / stride)
                return values;
            for (var i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<Item>(buffer + i * stride);
                if (item.Value.Status <= 1 && double.IsFinite(item.Value.Number) && item.Value.Number >= 0)
                    values.Add((Marshal.PtrToStringUni(item.Name) ?? "", item.Value.Number));
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return values;
    }
    public void Dispose()
    {
        if (query != IntPtr.Zero) PdhCloseQuery(query);
    }
}
