using System.Diagnostics;

namespace MiIALocal.Core;

public sealed record EngineWorker(string Name,int? Id);
public static class EngineResources
{
    public static bool NeedsSpace(long available,long required,long video,long minimum) =>
        available>=0 && video>=0 && (available<required || video<minimum);

    public static async Task<string> ReadAsync(IEnumerable<EngineWorker> engines,CancellationToken ct)
    {
        var rows=engines.Where(e=>e.Id>0).DistinctBy(e=>e.Id).ToArray();
        if(rows.Length==0) return "No hay motores cargados.";
        using var counters=new AjaxCounters();
        counters.Add("gpu",@"\GPU Process Memory(*)\Dedicated Usage");
        await counters.SampleAsync(ct);
        var gpu=counters.Read("gpu");
        var result=new List<string>();
        foreach(var row in rows)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var process=Process.GetProcessById(row.Id!.Value);
                var video=gpu.Where(g=>AjaxMetrics.Pid(g.Instance)==row.Id).ToArray();
                var dedicated=video.Length==0 ? "sin lectura" : $"{video.Sum(v=>v.Number)/1048576:N0} MiB";
                result.Add($"{row.Name} · RAM {process.WorkingSet64/1048576:N0} MiB · VRAM {dedicated}");
            }
            catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            { result.Add(row.Name+" · sin lectura"); }
        }
        return string.Join("\n",result)+"\nRAM residente y memoria dedicada por proceso en todos los adaptadores. Puede haber memoria compartida.";
    }
}
