namespace MiIALocal.Core;

public static class PreparationStorage
{
    public static IReadOnlyDictionary<string, long> Requirements(AppPaths paths, AppSettings settings)
    {
        var result = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase)
        {
            [Path.GetPathRoot(paths.Root)!] = 4_000_000_000
        };
        if (settings.EngineMode == EngineMode.Qwen4)
        {
            var drive = Path.GetPathRoot(paths.ModelDirectoryPath(settings))!;
            var remaining = new[] { QwenPlannerProfile.Model, QwenPlannerProfile.Embeddings }.Sum(asset =>
                asset.Bytes!.Value - VerifiedDownloader.PersistedBytes(asset, QwenPlannerProfile.ModelPath(paths, settings, asset)));
            result[drive] = result.GetValueOrDefault(drive) + remaining + 1_000_000_000;
        }
        else if (settings.EngineMode == EngineMode.Inkling)
        {
            var drive = Path.GetPathRoot(paths.ModelDirectoryPath(settings))!;
            var remaining = InklingProfile.Draft.Bytes!.Value - VerifiedDownloader.PersistedBytes(InklingProfile.Draft, paths.InklingDraftPath(settings));
            if (string.IsNullOrWhiteSpace(settings.ImportedInklingModel))
                remaining += InklingProfile.Model.Bytes!.Value - VerifiedDownloader.PersistedBytes(InklingProfile.Model, paths.ActiveModelPath(settings));
            result[drive] = result.GetValueOrDefault(drive) + remaining + 1_000_000_000;
        }
        else if (string.IsNullOrWhiteSpace(paths.ImportedModelPath(settings)))
        {
            var drive = Path.GetPathRoot(paths.ModelDirectoryPath(settings))!;
            if (settings.EngineMode is EngineMode.NInfer5080 or EngineMode.Basalt or EngineMode.Glimmer)
            {
                var asset = ReleaseProfile.ModelFor(settings);
                var remaining = asset.Bytes!.Value - VerifiedDownloader.PersistedBytes(asset, paths.ActiveModelPath(settings));
                result[drive] = result.GetValueOrDefault(drive) + remaining + 1_000_000_000;
            }
            else result[drive] = 30_000_000_000;
        }
        return result;
    }
    public static void Check(AppPaths paths, AppSettings settings)
    {
        foreach (var (drive, required) in Requirements(paths, settings))
            if (new DriveInfo(drive).AvailableFreeSpace < required) throw new IOException($"Necesitás aproximadamente {required / 1_000_000_000} GB libres en {drive} para preparar esta versión.");
    }
}
