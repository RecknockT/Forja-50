namespace MiIALocal.Core;

/// <summary>Motor de desarrollo local. La selección dura solo la sesión de Forja.</summary>
public sealed class BasaltCandidate(string artifacts, AppPaths? testProfile = null, decimal testBudgetGiB = 7)
{
    internal decimal ExpertBudgetGiB { get; } = testBudgetGiB switch
    {
        7 => 7,
        6 or 6.25m when testProfile != null => testBudgetGiB,
        6 or 6.25m => throw new ArgumentException("La prueba requiere un perfil aislado.", nameof(testProfile)),
        _ => throw new ArgumentOutOfRangeException(nameof(testBudgetGiB))
    };
    internal string Root { get; } = Path.GetFullPath(Path.Combine(artifacts, "vision12", "src"));
    internal string Data { get; } = testProfile == null
        ? Path.GetFullPath(Path.Combine(artifacts, "vision12", "forja-run"))
        : Path.Combine(testProfile.Root, "basalt12");
    internal string Binary => Path.Combine(Root, "bin", "basalt.exe");
    public bool Available => File.Exists(Binary) && File.Exists(Path.Combine(Root, "serve", "server.py"))
        && File.Exists(Path.Combine(Root, "serve", "handler_chat.py"));

    public static bool Supports(AppSettings settings, GpuInfo? gpu) =>
        gpu is { IsSupported: true, IsRtx3090: false, HasRequiredMemory: true }
        && settings.EngineMode == EngineMode.Basalt && !settings.UseUncensored
        && settings.ContextTokens is QwenPlannerProfile.Context or QwenPlannerProfile.ExtendedContext;

    internal string[] AdapterArguments(string adapter, string[] args)
    {
        // El intérprete embebido de 0.10 omite el directorio actual al resolver módulos.
        const string boot = "import os,runpy,sys;sys.path.insert(0,os.getcwd());runpy.run_path(sys.argv.pop(1),run_name='__main__')";
        return ["-B", "-c", boot, adapter, .. args.Skip(3)];
    }
}
