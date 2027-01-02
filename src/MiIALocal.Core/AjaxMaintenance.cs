using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MiIALocal.Core;

public sealed record AppUpgrade(string Id, string Installed, string Available, string Site, bool Hardware)
{
    internal int? Comparison => Compare(Installed, Available);
    internal static int? Compare(string installed, string available)
    {
        static Version? Parse(string value)
        {
            var parts = value.Split('.');
            if (parts.Length > 4 || parts.Any(p => !Regex.IsMatch(p, @"^[0-9]{1,8}$"))) return null;
            return Version.Parse(string.Join(".", parts.Concat(Enumerable.Repeat("0",4-parts.Length))));
        }
        return Parse(available) is {} next && Parse(installed) is {} current ? next.CompareTo(current) : null;
    }
    public bool Eligible => !Hardware && Comparison > 0 && OfficialCatalog.Supports(Id,Site);
    public bool Automatic => Eligible && Id=="Microsoft Edge";
    public override string ToString() => $"{Id} · {(Installed.Length == 0 ? "sin versión local" : Installed)} · " + (Comparison switch
    {
        > 0 => $"disponible {Available}",
        0 => "coincide con la versión publicada",
        < 0 => $"local posterior a {Available}",
        _ => "sin verificar" + (Available.Length > 0 ? $" · publicada {Available}" : "")
    });
}

public sealed record MaintenanceReport(List<AppUpgrade> Apps, int Unsupported)
{
    private string Describe(bool hardware)
    {
        var items = Apps.Where(a => a.Hardware == hardware).ToList();
        return (hardware ? "Componentes" : "Programas") + $" · {items.Count(a => a.Comparison > 0)} con novedades · {items.Count(a => a.Comparison == null)} sin verificar"
            + (hardware ? "" : $" · {Unsupported} entradas fuera del catálogo");
    }
    public string Programs => Describe(false);
    public string Drivers => Describe(true);
    public string Summary => Programs + "\n" + Drivers + "\n" + string.Join("\n", Apps.OrderByDescending(a => a.Comparison > 0))
        + "\nFuentes y opciones en Personal → Actualizaciones.";
}

internal sealed record MachineItem(string Kind, string Name, string Version, string Vendor, string Model);
public static class AjaxMaintenance
{
    public static bool IsRequest(string question)
    {
        var q = AjaxContext.Normalize(question.Trim()).Trim('¿','?','!','.');
        if (Regex.IsMatch(q,@"^(recorda que|recuerda que|guarda en|recordame|avisame|recordarme|recuerdame)\b")) return false;
        if (Regex.IsMatch(q,@"^(que es|que son|para que sirve|explicame|como funciona)\b")) return false;
        return Regex.IsMatch(q, @"\b(drivers?|controlador(?:es)?|firmware|bios|chipset|actualizacion(?:es)?|desactualizad[ao]s?)\b")
            || Regex.IsMatch(q, @"\b(actualiza\w*|ultima version|version nueva|nueva version)\b") &&
               Regex.IsMatch(q, @"\b(programas?|aplicacion(?:es)?|apps?|software|componentes?|hardware|node|bitwarden|github|dotnet|logitech|parsec|equipo|pc|gpu|placa|ssd|rtx|radeon|nvidia|realtek|amd|intel|chrome|firefox|edge|brave|git|discord|steam|gromi|forja)\b");
    }

    private const string Inventory = """
        $ErrorActionPreference='Stop'
        $board=Get-CimInstance Win32_BaseBoard | Select-Object -First 1
        function Write-InventoryItem($kind,$name,$version,$vendor,$model) {
          [pscustomobject]@{Kind=[string]$kind;Name=[string]$name;Version=[string]$version;Vendor=[string]$vendor;Model=[string]$model}
        }
        $items=@(
          Write-InventoryItem BIOS $board.Product (Get-CimInstance Win32_BIOS).SMBIOSBIOSVersion $board.Manufacturer ''
          Get-CimInstance Win32_PnPSignedDriver -Filter "DeviceClass='DISPLAY' OR DeviceClass='MEDIA' OR DeviceClass='NET' OR DeviceClass='Bluetooth'" |
            Where-Object {$_.DeviceName -and $_.DriverProviderName -and $_.DriverProviderName -notmatch 'Microsoft' -and $_.DeviceID -match '^(PCI|USB|HDAUDIO)\\'} |
            ForEach-Object { Write-InventoryItem Device $_.DeviceName $_.DriverVersion $_.DriverProviderName ($_.DeviceID -split '\\')[1] }
          Get-CimInstance Win32_DiskDrive | ForEach-Object {Write-InventoryItem Disk $_.Model $_.FirmwareRevision '' ''}
          Get-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*','HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*','HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue |
            Where-Object {$_.DisplayName -and !$_.SystemComponent} |
            ForEach-Object {
              $version=$_.DisplayVersion
              if ($_.DisplayName -eq 'Git' -and $_.InstallLocation -match '^[A-Za-z]:\\') {
                $binary=Get-Item -LiteralPath (Join-Path $_.InstallLocation 'cmd\git.exe') -ErrorAction SilentlyContinue
                if ($binary.VersionInfo.ProductVersion -like "$version.windows.*") {$version=$binary.VersionInfo.ProductVersion}
              }
              $arch=if ($_.PSPath -match 'WOW6432Node') {'x86'} else {'native'}
              Write-InventoryItem App $_.DisplayName $version $_.Publisher $arch
            }
        )
        ConvertTo-Json -Compress -InputObject $items
        """;

    internal static async Task<string> ReadAsync(string command, CancellationToken ct, string? file = null, string? input = null)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"))
        {
            UseShellExecute = false, RedirectStandardInput = input != null, CreateNoWindow = true, RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8, RedirectStandardError = true
        };
        if (file != null) start.Environment["FORJA_PACKAGE"] = file;
        foreach (var arg in new[]{"-NoProfile","-NonInteractive","-Command","[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)\n"+command})
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(45));
        using var stop = limit.Token.Register(() => { try { process.Kill(); } catch (InvalidOperationException) {} });
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        if (input != null)
        {
            await process.StandardInput.WriteLineAsync(input.AsMemory(),limit.Token);
            process.StandardInput.Close();
        }
        await process.WaitForExitAsync(limit.Token);
        await errors;
        if (process.ExitCode != 0) throw new IOException("No pude verificar los datos del equipo.");
        return (await output).Trim();
    }

    public static async Task<string> RecentErrorsAsync(CancellationToken ct)
    {
        var summary = await ReadAsync("""
            $ErrorActionPreference='Stop'
            try {
              Get-WinEvent -FilterHashtable @{LogName='System';Level=1,2;StartTime=(Get-Date).AddDays(-1)} -MaxEvents 100 |
                Group-Object ProviderName,Id | Sort-Object Count -Descending | Select-Object -First 8 |
                ForEach-Object { "$($_.Count) x $($_.Name)" }
            } catch { if ($_.FullyQualifiedErrorId -notlike 'NoMatchingEventsFound*') {throw} }
            exit 0
            """,ct);
        return summary.Length == 0 ? "Sin errores del sistema en las últimas 24 horas." :
            "Errores y eventos críticos en 24 horas · hasta 100 eventos, agrupados por origen e ID\n" + summary;
    }

    internal static async Task<MachineItem[]> InventoryAsync(CancellationToken ct) =>
        JsonSerializer.Deserialize<MachineItem[]>(await ReadAsync(Inventory,ct)) ?? throw new InvalidDataException();

    public static async Task<MaintenanceReport> ScanAsync(CancellationToken ct) =>
        await OfficialCatalog.CheckAsync(await InventoryAsync(ct), OfficialCatalog.FetchAsync,
            OperatingSystem.IsWindowsVersionAtLeast(10,0,22000) && System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.X64, ct);

    internal static bool Allowed(AppUpgrade app, AjaxPersonal settings, bool confirmed) =>
        app.Eligible && (confirmed && settings.Mode is MaintenanceMode.Ask or MaintenanceMode.Selected ||
            app.Automatic && settings.Weekly && settings.Mode == MaintenanceMode.Selected && settings.Allowed.Contains(app.Id));

    public static async Task<string> UpgradeAsync(AppUpgrade app, AjaxPersonal settings, bool confirmed, CancellationToken ct, Func<bool>? web = null)
    {
        if (!Allowed(app,settings,confirmed) || AjaxPersonal.Playing()) return "Instalación no autorizada o juego activo.";
        return await OfficialCatalog.InstallAsync(app, () => web?.Invoke() != false && Allowed(app,settings,confirmed) && !AjaxPersonal.Playing(), ct);
    }
}
