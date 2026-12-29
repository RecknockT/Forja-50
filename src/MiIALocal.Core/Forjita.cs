using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MiIALocal.Core;

// Only a child process with its own bot identity may request a scoreboard.
// The shared Gromi chat pipe cannot initiate commands.
internal sealed class Forjita
{
    private volatile string status = "conectando";
    private readonly string home;
    private readonly Func<JsonArray, CancellationToken, Task<byte[]>> chat;
    internal string Status => status;
    internal Task Completion { get; }

    private Forjita(string home, Func<JsonArray, CancellationToken, Task<byte[]>> chat, CancellationToken ct)
    {
        this.home = home;
        this.chat = chat;
        Completion = Task.Run(() => RunAsync(ct));
    }

    internal static Forjita? Start(AppPaths paths, Func<JsonArray, CancellationToken, Task<byte[]>> chat, CancellationToken ct)
    {
        try
        {
            var settings = ForjitaSettings.Load(paths);
            settings.Validate();
            return settings.Enabled ? new(ForjitaSettings.Home(paths), chat, ct) : null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or UnauthorizedAccessException) { return null; }
    }

    internal static async Task<string> ReportAsync(string url, Func<JsonArray, CancellationToken, Task<byte[]>> chat, CancellationToken ct)
    {
        var parts = new JsonArray(
            new JsonObject { ["type"] = "text", ["text"] = "@Forjita lecheá" },
            new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = url } });
        if (!GromiLight.ValidPicture(parts)) return "null";
        var messages = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = parts });
        using var result = JsonDocument.Parse(await chat(messages, ct));
        return result.RootElement.TryGetProperty("forja_damage_v1", out var report)
            ? JsonSerializer.Serialize(report) : "null";
    }

    private async Task RunAsync(CancellationToken ct)
    {
        var exe = ForjitaSettings.Exe;
        if (!File.Exists(exe) || !File.Exists(Path.Combine(home, "forjita.dpapi")))
        {
            status = "falta el conector o su identidad";
            return;
        }
        var utf8 = new UTF8Encoding(false);
        var start = new ProcessStartInfo(exe, "--serve")
        {
            WorkingDirectory = home, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true,
            StandardInputEncoding = utf8, StandardOutputEncoding = utf8
        };
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var process = Process.Start(start) ?? throw new IOException();
                try
                {
                    while (await process.StandardOutput.ReadLineAsync(ct) is { } line)
                    {
                        if (line.StartsWith("status ", StringComparison.Ordinal)) status = line[7..];
                        if (!line.StartsWith("vision ", StringComparison.Ordinal)) continue;
                        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        deadline.CancelAfter(TimeSpan.FromSeconds(180));
                        var report = await ReportAsync(line[7..], chat, deadline.Token);
                        await process.StandardInput.WriteLineAsync(report.AsMemory(), ct);
                    }
                }
                finally
                {
                    process.StandardInput.Close();
                    if (!process.HasExited) process.Kill();
                    await process.WaitForExitAsync();
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException
                or System.ComponentModel.Win32Exception or OperationCanceledException or HttpRequestException)
            {
                if (ct.IsCancellationRequested) break;
            }
            status = "sin conexión · revisar configuración";
            try { await Task.Delay(TimeSpan.FromSeconds(30), ct); }
            catch (OperationCanceledException) { break; }
        }
    }
}
