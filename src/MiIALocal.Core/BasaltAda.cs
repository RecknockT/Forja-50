using System.Text.Json;

namespace MiIALocal.Core;

public static class BasaltAda
{
    public const int ReserveMiB = 1536;
    public const int WarningMiB = 1024;
    public const string Id = "basalt-rtx40-0.3.21";
    internal const string DirectoryName = "basalt-rtx40-v0.3.21-windows-x64";
    internal const string Tag = "Basalt-RTX40-v0.3.21";
    internal const string Commit = "1ff0a76972138503a592871c622ab3dc50caba24";
    internal const string Sha256 = "df4de975e41ce5d49bb1d1f6ee82210fac0bac4258c50b1ba7e37834aeb25936";
    internal const long Bytes = 80705012;
    private const string Repository = "FahadAlAlawi/Basalt-RTX40";
    internal const string FileName = DirectoryName + ".zip";
    internal const string Url = "https://github.com/" + Repository + "/releases/download/" + Tag + "/" + FileName;
    public static bool Active(AppSettings settings) => GpuProfiles.Is4080(settings) && settings.EngineMode == EngineMode.Basalt;

    public static bool WarnLowVram(AppSettings settings, long freeMiB) => Active(settings) && freeMiB < WarningMiB;

    // Verify the exact tag and GitHub's asset digest before handing the ZIP to VerifiedDownloader.
    internal static async Task<DownloadAsset> ResolveAsync(HttpClient client, CancellationToken ct)
    {
        async Task<JsonDocument> GetAsync(string path)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/{path}");
            request.Headers.UserAgent.ParseAdd("Forja50/1.0");
            using var response = await client.SendAsync(request, ct);
            response.EnsureSuccessStatusCode();
            return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
        }
        try
        {
            using var release = await GetAsync("releases/tags/" + Tag);
            var root = release.RootElement;
            if (root.GetProperty("tag_name").GetString() != Tag || root.GetProperty("draft").GetBoolean()
                || root.GetProperty("prerelease").GetBoolean()) throw new InvalidDataException();
            using var reference = await GetAsync("git/ref/tags/" + Tag);
            if (reference.RootElement.GetProperty("object").GetProperty("sha").GetString() != Commit)
                throw new InvalidDataException();
            var asset = root.GetProperty("assets").EnumerateArray().Single(a => a.GetProperty("name").GetString() == FileName);
            var digest = asset.GetProperty("digest").GetString();
            var size = asset.GetProperty("size").GetInt64();
            if (asset.GetProperty("browser_download_url").GetString() != Url || size != Bytes ||
                digest != "sha256:" + Sha256) throw new InvalidDataException();
            return new(Id, "Basalt-RTX40 0.3.21", Url, Sha256, FileName, Bytes);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or InvalidOperationException
            or KeyNotFoundException or JsonException or FormatException)
        {
            throw new InvalidDataException("No se pudo verificar Basalt-RTX40 0.3.21 para Windows. Reintentá o elegí Qwen Swift como respaldo.", ex);
        }
    }
}
