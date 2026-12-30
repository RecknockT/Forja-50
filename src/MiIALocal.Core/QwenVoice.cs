namespace MiIALocal.Core;

public sealed partial class QwenVoice(AppPaths paths)
{
    public const string Deep = "qwen-tts-deep";
    public const string Warm = "qwen-tts-warm";
    public const string Preview = "El proyecto ya está listo. Encontré dos errores, los corregí y ahora podemos probar la nueva versión.";
    public string Folder => Path.Combine(paths.Runtime, "qwen3-tts-int4");
    private string Engine => Path.Combine(Folder, "cpu-v1");
    public string Executable => Path.Combine(Engine, "python.exe");
    private static string EngineMarker => ".ready-" + Convert.ToHexString(
        System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
            string.Concat(Packages.Select(p => p.Sha256)))))[..16];
    private bool EngineReady => File.Exists(Executable) && File.Exists(Path.Combine(Engine, EngineMarker))
        && new[] { "numpy", "tokenizers", "onnxruntime", "packaging" }.All(name => File.Exists(Path.Combine(Engine, name, "__init__.py")));
    private bool Present(DownloadAsset asset) => new FileInfo(Path.Combine(Folder, asset.FileName)) is { Exists: true } f && f.Length == asset.Bytes;
    public bool Ready => EngineReady && Model.All(Present);
    public int DownloadMB => (int)Math.Ceiling((Model.Where(a => !Present(a)).Sum(a => a.Bytes!.Value)
        + (EngineReady ? 0 : Packages.Sum(a => a.Bytes!.Value))) / 1_000_000d);

    public async Task PrepareAsync(VerifiedDownloader downloader, IProgress<PreparationProgress>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Folder);
        if (!EngineReady)
        {
            foreach (var package in Packages)
                await downloader.DownloadAsync(package, Path.Combine(paths.Downloads, package.FileName), progress, ct);
            progress?.Report(new("Preparando Qwen3-TTS en CPU"));
            var staging = Engine + ".stage-" + Guid.NewGuid().ToString("N");
            await Task.Run(() =>
            {
                foreach (var package in Packages)
                    SafeArchive.Extract(Path.Combine(paths.Downloads, package.FileName), staging, ct);
            }, ct);
            ct.ThrowIfCancellationRequested();
            AppPaths.AtomicWrite(Path.Combine(staging, EngineMarker), "1");
            if (Directory.Exists(Engine)) Directory.Move(Engine, Engine + ".previous-" + Guid.NewGuid().ToString("N"));
            Directory.Move(staging, Engine);
            if (!EngineReady) throw new InvalidDataException("Faltan componentes de Qwen3-TTS.");
        }
        foreach (var asset in Model)
            await downloader.DownloadAsync(asset, Path.Combine(Folder, asset.FileName), progress, ct);
        if (!Ready) throw new InvalidDataException("No se pudo preparar Qwen3-TTS.");
    }
}
