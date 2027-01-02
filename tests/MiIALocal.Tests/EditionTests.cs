using MiIALocal.Core;
using System.Text.Json;

internal static class EditionTests
{
    internal static void Run(string edition)
    {
        void Check(bool value, string problem)
        {
            if (!value) throw new InvalidDataException(edition + " · " + problem);
        }
        var amd = edition == "AMD";
        Check(AmdEdition.Enabled == amd, "Edición equivocada.");
        var models = new[] { ("5700 XT",8192), ("9060",8192), ("9060 XT",8192), ("9060 XT",16384) };
        foreach (var (name, total) in models)
        {
            var card = new GpuInfo(0, "AMD Radeon RX " + name, total, total-800, "DXGI", "luid_a");
            var report = new HardwareReport([card], 32);
            Check((report.Problem == null) == amd, card.Name);
            Check((report with { RamGiB = 16 }).Problem != null, "Límite de RAM");
            var gpu = AmdEdition.Device($"Available devices:\n  Vulkan0: AMD Radeon(TM) Graphics (16384 MiB, 8100 MiB free)\n  Vulkan1: {card.Name} ({total} MiB, 6700 MiB free)\n", card);
            Check(gpu == "Vulkan1", "Orden de Vulkan.");
            var sample = AmdEdition.Usage(card, [("luid_b_phys_0",4096d*1048576), ("luid_a_phys_0",1500d*1048576)]);
            Check(sample.FreeMiB == total - 1500, "Contabilidad de VRAM.");
            foreach (var invalid in new[] { -1d, double.NaN, double.PositiveInfinity })
            {
                try
                {
                    AmdEdition.Usage(card, [("luid_a_phys_0", invalid)]);
                    throw new Exception("Se aceptó una medición de VRAM inválida.");
                }
                catch (IOException) { }
            }
            Check(AmdEdition.Usage(card, [("luid_a_phys_0", double.MaxValue)]).FreeMiB == 0,
                "El desborde se interpretó como VRAM disponible.");
            var args = AjaxAssistant.Arguments("model", 8000,"test",0,1800,vulkan:gpu);
            Check(args.Contains(amd ? "Vulkan1" : "CUDA0"), "Dispositivo de Ajax.");
            Check(AjaxBalance.Capacity(AjaxMode.Automatic,total) == (amd && total == 8192 ? 6144 : 8192), "Objetivo de VRAM.");
        }
        foreach (var wrong in new[]{"5700","5700 XT Laptop","9060M","9060 XT Laptop","9070 XT","9060 XT OC"})
            Check(!AmdEdition.Matches("AMD Radeon RX "+wrong,8192), wrong);
        Check(!AmdEdition.Matches("AMD Radeon RX 9060",16384) && !AmdEdition.Matches("AMD Radeon RX 5700 XT",4096),"VRAM inválida.");
        var nvidia = new GpuInfo(0,"NVIDIA GeForce RTX 5080",16384,15000,"driver");
        Check(nvidia.IsSupported != amd, "Filtro NVIDIA.");
        foreach (var wrong in new[] { "Vulkan0: AMD Radeon RX 9060 (8192 MiB, 7000 MiB free)",
            "Vulkan0: AMD Radeon RX 5700 XT (8192 MiB, 7000 MiB free)\nVulkan1: AMD Radeon RX 5700 XT (8192 MiB, 7000 MiB free)" })
        {
            bool refused = false;
            try { AmdEdition.Device(wrong, new(0,"AMD Radeon RX 5700 XT",8192,7000,"")); }
            catch (IOException) { refused = true; }
            Check(refused, "Selección ambigua o incompatible.");
        }
        var assets = AjaxAssistant.Components(AjaxMode.Automatic);
        Check(assets.Contains(AmdEdition.Vulkan) == amd && assets.Contains(InklingProfile.Cuda) != amd, "Motores mezclados.");
        Check(!AjaxAssistant.Components(AjaxMode.Cpu).Contains(AmdEdition.Vulkan), "Modo CPU.");
        Check(GromiLight.UseGpu(0,6000,8192) == amd && !GromiLight.UseGpu(1,16000,8192), "Perfil de Gromi.");
        Check(AppPaths.DefaultDataRoot("test").EndsWith("Forja 50 AMD") == amd, "Datos no aislados.");
        foreach (var portable in new[] {true,false})
        {
            var suffix = portable ? "Portable-win-x64.zip" : "Setup.exe";
            string FileFor(bool red) => (red ? "Forja-50-AMD-" : "Forja-50-") + "1.2.3-dev-" + suffix;
            string Index(params bool[] editions) => JsonSerializer.Serialize(new[]{new { draft=false, prerelease=true, tag_name="v1.2.3-dev",
                assets=editions.Select(red=> new { name=FileFor(red), digest="sha256:"+new string('a',64),size=123,
                    browser_download_url=AppUpdates.ReleasesUrl+"/download/v1.2.3-dev/"+FileFor(red) })}});
            Check(AppUpdates.Select(Index(false,true),"1.0.0-dev",portable)?.Asset.FileName == FileFor(amd), "Actualización cruzada.");
            Check(AppUpdates.Select(Index(!amd),"1.0.0-dev",portable) == null,"Aceptó otra edición.");
        }
        Console.WriteLine("PASS " + edition + " · perfiles, motor, memoria y actualizador");
    }
}
