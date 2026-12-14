using System.Text;
using System.Text.Json;

namespace MiIALocal.Core;

public static class AgentConfiguration
{
    public static string ProjectUrl(int port, string project)
    {
        var encoded = EncodePathSegment(Path.GetFullPath(project));
        return $"http://127.0.0.1:{port}/{encoded}/session";
    }

    private static string ChatPath(int port) => $"/server/{EncodePathSegment($"http://127.0.0.1:{port}")}/session/";

    public static string ChatUrl(int port, string id)
    {
        return $"http://127.0.0.1:{port}{ChatPath(port)}{Uri.EscapeDataString(id)}";
    }

    private static string EncodePathSegment(string value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(value))
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string? SessionId(Uri? source, int port, string project)
    {
        if (source is not { IsAbsoluteUri: true } || source.Scheme != "http" || source.Host != "127.0.0.1" || source.Port != port)
            return null;
        var prefix = new Uri(ProjectUrl(port, project)).AbsolutePath + "/";
        if (!source.AbsolutePath.StartsWith(prefix, StringComparison.Ordinal))
            prefix = ChatPath(port);
        if (!source.AbsolutePath.StartsWith(prefix, StringComparison.Ordinal)) return null;
        var id = source.AbsolutePath[prefix.Length..];
        return id.StartsWith("ses_", StringComparison.Ordinal) && id.Length is > 4 and <= 100
            && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') ? id : null;
    }
    public static string Build(int modelPort, string apiKey, string instructionFile, int contextTokens = ReleaseProfile.Context, EngineTuning? tuning = null, string modelName = "Qwen 27B · Forja 50", string modelId = "qwen-local")
    {
        tuning ??= new();
        var model = new { name = modelName, tool_call = true, limit = new { context = contextTokens, output = tuning.MaxOutput } };
        return JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["model"] = "local/" + modelId, ["small_model"] = "local/" + modelId, ["enabled_providers"] = new[] { "local" },
            ["default_agent"] = "build",
            ["autoupdate"] = false, ["share"] = "disabled",
            ["shell"] = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "WindowsPowerShell", "v1.0", "powershell.exe"),
            ["instructions"] = new[] { instructionFile },
            ["provider"] = new { local = new { npm = "@ai-sdk/openai-compatible", name = "Forja 50", options = new { baseURL = $"http://127.0.0.1:{modelPort}/v1", apiKey, timeout = 180000, chunkTimeout = 90000 }, models = new Dictionary<string, object> { [modelId] = model } } },
            ["permission"] = new { external_directory = "ask", doom_loop = "ask", task = "deny", bash = new Dictionary<string, string> { ["*"] = "allow", ["git push*"] = "ask", ["git reset --hard*"] = "ask", ["git clean*"] = "ask", ["git branch -D*"] = "ask", ["Remove-Item*"] = "ask", ["rm *"] = "ask", ["del *"] = "ask", ["rmdir *"] = "ask" } },
            ["compaction"] = new { auto = true, prune = true },
            ["agent"] = new { build = new { temperature = tuning.AgentTemperature }, plan = new { disable = true } }
        });
    }
    public static string InstructionsForGitHub(bool configured) => Instructions + "\n" +
        (configured
            ? "Forja tiene una cuenta de GitHub guardada y configuró Git por HTTPS para esta sesión. Consultá el nombre público con `git config --get credential.https://github.com.username`."
            : "Forja no configuró una cuenta de GitHub para esta sesión. Puede existir una autenticación externa de Git o SSH.") + "\n" +
        """
        GitHub CLI (gh) tiene una sesión independiente. No deduzcas el estado de Forja de gh auth status, de user.name ni de user.email.
        Si preguntan por el acceso al proyecto de GitHub, comprobá la lectura con git ls-remote origin HEAD si existe ese remoto. Distinguí cuenta guardada, lectura y permiso de escritura. Un repo público puede leerse sin sesión. No pruebes con push.
        No muestres tokens, credenciales, URLs con claves ni el entorno completo. No solicites otro inicio de sesión por un fallo de gh si Git funciona.
        """;

    public const string Instructions = """
        Respondé en español claro. Antes de modificar el proyecto leé sus instrucciones AGENTS.md y las referencias que indiquen.
        Si el pedido es solo planificar, devolvé el plan sin modificar archivos del proyecto.
        Inspeccioná git status y conservá los cambios previos del usuario. Usá herramientas reales para leer, editar y ejecutar pruebas.
        Trabajás en Windows con PowerShell, rutas de Windows y Git local. Revisá el diff y no afirmes haber probado algo si no lo ejecutaste.
        No incluyas la palabra codex en nombres de ramas. No hagas push ni publiques sin instrucción explícita del usuario.
        Antes de un commit comprobá que incluya solo los archivos de la tarea. No borres cambios ajenos ni crees subagentes.
        No leas credenciales ajenas a la tarea. Mantené las tareas acotadas y evitá volcar archivos enormes al contexto.
        """;
}
