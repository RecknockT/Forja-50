using System.Globalization;
using System.Text.Json;

namespace MiIALocal.Core;

public static class BasaltProfile
{
    public const string ModelName = "Qwen4-35B-A3B · Basalt NVFP4 + MTP";
    public const int MinimumFreeMiB = 14000;
    public const int ReserveMiB = 1050;
    internal const string DirectoryName = "basalt-v0.8.0-windows-x64";
    public static readonly DownloadAsset Engine = new("basalt-0.8.0", "Basalt 0.8.0",
        "https://github.com/jesdga95/basalt/releases/download/v0.8.0/" + DirectoryName + ".zip",
        "2fdcc6b2a0644152b075539fbabb11671398afb20a45163283024eed8b5a26bd", DirectoryName + ".zip", 91517185);
    public static readonly DownloadAsset Model = new("basalt-qwen4", ModelName,
        "https://huggingface.co/jesdga/Qwen4-35B-A3B-Basalt/resolve/e986e975935d96b01f491dd9f9bf4ca9dce112d5/Qwen4-35B-A3B-NVFP4.basalt",
        "09bc931b1a7b8e2544fcc2b9d8c567f72e778fd4b4cbad0d7c21f7a74e3d07c0", "Qwen4-35B-A3B-NVFP4.basalt", 34384266513);

    internal static readonly DownloadAsset[] Packages =
    [
        ReleaseProfile.EmbeddedPython,
        new("basalt-colorama", "Basalt · colorama", "https://files.pythonhosted.org/packages/d1/d6/3965ed04c63042e047cb6a3e6ed1a63a35087b6a609aa3a15ed8ac56c221/colorama-0.4.6-py2.py3-none-any.whl",
            "4f1d9991f5acc0ca119f9d443620b77f9d6b33703e51011c16baf57afb285fc6", "colorama-0.4.6-py2.py3-none-any.whl", 25335),
        new("basalt-jinja2", "Basalt · jinja2", "https://files.pythonhosted.org/packages/62/a1/3d680cbfd5f4b8f15abc1d571870c5fc3e594bb582bc3b64ea099db13e56/jinja2-3.1.6-py3-none-any.whl",
            "85ece4451f492d0c13c5dd7c13a64681a86afae63a5f347908daf103ce6d2f67", "jinja2-3.1.6-py3-none-any.whl", 134899),
        new("basalt-markupsafe", "Basalt · markupsafe", "https://files.pythonhosted.org/packages/aa/5b/bec5aa9bbbb2c946ca2733ef9c4ca91c91b6a24580193e891b5f7dbe8e1e/markupsafe-3.0.3-cp312-cp312-win_amd64.whl",
            "26a5784ded40c9e318cfc2bdb30fe164bdb8665ded9cd64d500a34fb42067b1c", "markupsafe-3.0.3-cp312-cp312-win_amd64.whl", 15105),
        new("basalt-numpy", "Basalt · numpy", "https://files.pythonhosted.org/packages/3c/a1/accf6d4f0c80c5d9ba9735d6b1550e444180599f34dec69ca01360f717ad/numpy-2.5.3-cp312-cp312-win_amd64.whl",
            "0a59a421a32580a009e8a1751345bf829631b990dc1794b80514ab722b435def", "numpy-2.5.3-cp312-cp312-win_amd64.whl", 12567828),
        new("basalt-pillow", "Basalt · pillow", "https://files.pythonhosted.org/packages/45/89/da2f7971a317f83d807fdd4065c0af40208e59e692cc43d315a71a0e96d1/pillow-12.3.0-cp312-cp312-win_amd64.whl",
            "a2b55dd6b2a4c4b7d87ffa56bdb33fdc5fdb9a462173861a7bc097f17d91cb09", "pillow-12.3.0-cp312-cp312-win_amd64.whl", 7227137),
        new("basalt-psutil", "Basalt · psutil", "https://files.pythonhosted.org/packages/b4/90/e2159492b5426be0c1fef7acba807a03511f97c5f86b3caeda6ad92351a7/psutil-7.2.2-cp37-abi3-win_amd64.whl",
            "eb7e81434c8d223ec4a219b5fc1c47d0417b12be7ea866e24fb5ad6e84b3d988", "psutil-7.2.2-cp37-abi3-win_amd64.whl", 137737),
        new("basalt-pypdf", "Basalt · pypdf", "https://files.pythonhosted.org/packages/d5/a9/ae11deef21eaac5113f8c3848da1c42423b7abeca0abc349bfec7abf4c4e/pypdf-7.0.1-py3-none-any.whl",
            "6131b764b046282357037309e7ef2a1b7679d4a5c53eed3db2bfbf7c673ddc2b", "pypdf-7.0.1-py3-none-any.whl", 416136),
        new("basalt-pyyaml", "Basalt · pyyaml", "https://files.pythonhosted.org/packages/86/bf/899e81e4cce32febab4fb42bb97dcdf66bc135272882d1987881a4b519e9/pyyaml-6.0.3-cp312-cp312-win_amd64.whl",
            "5fcd34e47f6e0b794d17de1b4ff496c00986e1c83f7ab2fb8fcfe9616ff7477b", "pyyaml-6.0.3-cp312-cp312-win_amd64.whl", 154003),
        new("basalt-regex", "Basalt · regex", "https://files.pythonhosted.org/packages/ad/d4/4dcd0a05d3e97ca829165df1c39717f899d1d484dac8a6032439f2cb8d6d/regex-2026.9.10-cp312-cp312-win_amd64.whl",
            "4db7d00c4afbfbb55b8e17b1e371da11418ea9389b030acec63c1fa4c7ad4b86", "regex-2026.9.10-cp312-cp312-win_amd64.whl", 277933),
        new("basalt-tqdm", "Basalt · tqdm", "https://files.pythonhosted.org/packages/a7/03/921a3d3c75785aca9ebfbfcabfbc3a1be12e2ab5265deb026d55a5a3f83e/tqdm-4.70.1-py3-none-any.whl",
            "c293e525e6fef9c20e8728fd4612df02a0aa31bb5fe91ecd93e123b1b7bffa73", "tqdm-4.70.1-py3-none-any.whl", 80199),
    ];

    public static string Root(AppPaths paths) => Path.Combine(paths.Runtime, Engine.Id, DirectoryName);
    public static string Python(AppPaths paths) => Path.Combine(Root(paths), "python.exe");
    private static string Binary(AppPaths paths) => Path.Combine(Root(paths), "bin", "basalt.exe");
    public static bool IsPrepared(AppPaths paths) => File.Exists(Python(paths)) && File.Exists(Binary(paths))
        && File.Exists(Path.Combine(Root(paths), "serve", "server.py"))
        && InklingProfile.CudaLibraries.All(file => File.Exists(Path.Combine(paths.InklingCudaDirectory, file)));

    public static string Configuration(string model, int gpu, int context)
    {
        QwenPlannerProfile.Validate(context);
        return JsonSerializer.Serialize(new
        {
            version = 2,
            engine = new Dictionary<string, object>
            {
                // Dejar espacio para OpenCode, Whisper y el proceso persistente de Qwen3-TTS en 32 GB.
                ["resident-budget-gib"] = 8, ["vram-reserve-mib"] = ReserveMiB,
                ["ple-io"] = "direct", ["drafter"] = "mtp", ["spec"] = 8
            },
            models = new[] { new Dictionary<string, object>
            {
                ["model"] = model, ["alias"] = QwenPlannerProfile.ModelId, ["gpu"] = gpu.ToString(CultureInfo.InvariantCulture),
                ["max-context"] = context, ["kv"] = "int8", ["reasoning-budget-tokens"] = 2048
            } }
        });
    }

    public static string[] Arguments(AppPaths paths, string model, int gpu, int context, int port, string key)
    {
        var config = Path.Combine(paths.Root, "basalt.json");
        AppPaths.AtomicWrite(config, Configuration(model, gpu, context));
        return ["-B", "-m", "serve.server", "--engine-bin", Binary(paths), "--health-loading", "503",
            "--config", config, "--host", "127.0.0.1", "--port", port.ToString(CultureInfo.InvariantCulture), "--api-key", key];
    }
}
