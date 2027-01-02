using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MiIALocal.Core;

internal static class OfficialCatalog
{
    internal const string EdgeSite = "https://www.microsoft.com/edge/business/download";
    private const string EdgeFeed = "https://edgeupdates.microsoft.com/api/products?view=enterprise";
    private const string Asus = "https://www.asus.com/supportonly/prime%20b650m-a%20ii/";
    private const string Amd = "https://www.amd.com/en/support/downloads/drivers.html";
    private const string Nvidia = "https://www.nvidia.com/en-us/geforce/drivers/";
    private static readonly HttpClient Client = new(new SocketsHttpHandler {
        AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    }) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 4*1024*1024,
          DefaultRequestHeaders = { { "User-Agent", "Forja50/1.0" } } };

    internal static Task<string> FetchAsync(string url, CancellationToken ct) => Client.GetStringAsync(url,ct);
    private sealed record Source(string Site, string? Feed = null, Func<string,string>? Extract = null);
    private static Source Page(string site,string pattern) => new(site,site,html =>
    {
        var text = Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html,"<[^>]+>"," ",RegexOptions.NonBacktracking)),@"\s+"," ");
        return Regex.Match(text,pattern,RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(250)).Groups[1].Value;
    });
    private static string Json(string body,Func<JsonElement,string?> read)
    {
        using var doc = JsonDocument.Parse(body);
        return read(doc.RootElement) ?? "";
    }
    private static Source Release(string repo) => new($"https://github.com/{repo}/releases/latest",
        $"https://api.github.com/repos/{repo}/releases/latest", body => Json(body, root =>
            root.GetProperty("prerelease").GetBoolean() || root.GetProperty("draft").GetBoolean()
                ? "" : root.GetProperty("tag_name").GetString()?.TrimStart('v').Replace(".windows.", ".")));
    private static Source? Program(string name) => name switch
    {
        "Microsoft Edge" => new(EdgeSite,EdgeFeed,body => Edge(body).Version),
        "Brave" => Release("brave/brave-browser"),
        "Git" => Release("git-for-windows/git"),
        "GitHub CLI" => Release("cli/cli"),
        "Bitwarden" => new("https://bitwarden.com/help/releasenotes/",
            "https://api.github.com/repos/bitwarden/clients/releases?per_page=30",body => Json(body,r =>
                r.EnumerateArray().Where(p => !p.GetProperty("prerelease").GetBoolean() && !p.GetProperty("draft").GetBoolean())
                    .Select(p=>p.GetProperty("tag_name").GetString()!).First(t=>t.StartsWith("desktop-v"))[9..])),
        "Logitech G HUB" => new("https://www.logitechg.com/ghub"),
        "Epic Games Launcher" => new("https://store.epicgames.com/download"),
        "Parsec" => new("https://parsec.app/downloads"),
        "Ubisoft Connect" => new("https://www.ubisoft.com/ubisoft-connect"),
        "AMD Install Manager" => new(Amd),
        "Mozilla Firefox" => new("https://www.mozilla.org/firefox/releases/",
            "https://product-details.mozilla.org/1.0/firefox_versions.json",body => Json(body,r => r.GetProperty("LATEST_FIREFOX_VERSION").GetString())),
        "Google Chrome" => new("https://www.google.com/chrome/",
            "https://versionhistory.googleapis.com/v1/chrome/platforms/win64/channels/stable/versions?pageSize=1",
            body => Json(body,r => r.GetProperty("versions")[0].GetProperty("version").GetString())),
        "Discord" => new("https://discord.com/download"),
        "Steam" => new("https://store.steampowered.com/news/group/4397053"),
        "Forja 50" => new("https://github.com/RecknockT/Forja-50/releases"),
        "AMD Software" or "AMD Chipset Software" => new(Amd),
        _ => null
    };

    private static Source? Vendor(string vendor)
    {
        if (vendor.Contains("NVIDIA",StringComparison.OrdinalIgnoreCase)) return new(Nvidia);
        if (vendor.Contains("Intel",StringComparison.OrdinalIgnoreCase)) return new("https://www.intel.com/content/www/us/en/download-center/home.html");
        if (vendor.Contains("Realtek",StringComparison.OrdinalIgnoreCase)) return new("https://www.realtek.com/");
        if (vendor.Contains("ASUS",StringComparison.OrdinalIgnoreCase)) return new("https://www.asus.com/support/download-center/");
        if (vendor.Contains("Advanced Micro Devices",StringComparison.OrdinalIgnoreCase) || vendor.StartsWith("AMD")) return new(Amd);
        return null;
    }

    private static Source? Identify(MachineItem entry,bool prime,bool win11,ref string name,ref string version)
    {
        if (entry.Kind == "BIOS")
        {
            name = "BIOS · "+name;
            return prime ? Page(Asus+"helpdesk_bios/",@"\bBIOS Version (\d{4}) \d+(?:\.\d+)? MB") : Vendor(entry.Vendor);
        }
        if (entry.Kind == "Disk")
        {
            if (name.StartsWith("ST1000DM010-")) return new("https://www.seagate.com/gb/en/support/internal-hard-drives/desktop-hard-drives/barracuda-3-5/?sku=ST1000DM010");
            if (Regex.IsMatch(name,@"^(TEAM |T-FORCE )")) return new("https://support.teamgroupinc.com/en/support/download.php?index_m1_id=1&index_m2_id=131");
            return null;
        }
        if (entry.Kind == "App")
        {
            if (Regex.IsMatch(name,@"^Forja 50( \d+\.\d+\.\d+-dev)?$"))
            {
                name="Forja 50 · en ejecución (dev)";
                version=ReleaseProfile.Version.Replace("-dev","");
                return new("https://github.com/RecknockT/Forja-50/releases",
                    "https://api.github.com/repos/RecknockT/Forja-50/releases?per_page=10",body => Json(body,r =>
                        r.EnumerateArray().Where(p=>!p.GetProperty("draft").GetBoolean())
                            .Select(p=>p.GetProperty("tag_name").GetString()!).First(t=>Regex.IsMatch(t,@"^v\d+\.\d+\.\d+-dev$"))[1..^4]));
            }
            if (entry.Model=="x86" && name is "GitHub CLI" or "Microsoft Edge" or "Node.js") return null;
            if (name=="Node.js" && Version.TryParse(version,out var node))
            {
                var prefix="v"+node.Major+".";
                return new("https://nodejs.org/en/download", "https://nodejs.org/dist/index.json",
                    body=>Json(body,r=>r.EnumerateArray().Select(p=>p.GetProperty("version").GetString()!)
                        .First(t=>t.StartsWith(prefix))[1..]));
            }
            var runtime=Regex.Match(name,@"^Microsoft Windows Desktop Runtime -? ?((\d+\.\d+)\.\d+) \(x64\)$");
            if (runtime.Success)
            {
                version=runtime.Groups[1].Value;
                return new("https://dotnet.microsoft.com/download/dotnet","https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json",
                    body=>Json(body,r=>r.GetProperty("releases-index").EnumerateArray().Single(p=>
                        p.GetProperty("channel-version").GetString()==runtime.Groups[2].Value).GetProperty("latest-runtime").GetString()));
            }
            if (name.StartsWith("NVIDIA App ")) return new("https://www.nvidia.com/en-us/software/nvidia-app/");
            if (name.StartsWith("MSI Afterburner ")) return new("https://www.msi.com/Landing/afterburner/graphics-cards");
            if (name.StartsWith("Inno Setup ")) return new("https://jrsoftware.org/isdl.php");
            if (name == "AMD Chipset Software" && win11 && prime)
                return Page(Amd+"/chipsets/am5/b650.html",@"Windows 11 - 64-Bit Edition Driver AMD Chipset Drivers Revision Number ([\d.]+) ");
            if (Regex.IsMatch(name,@"^Mozilla Firefox \(x64 [\w-]+\)$")) name = "Mozilla Firefox";
            if (name == "Brave" && Regex.IsMatch(version,@"^\d{3}\.1\.\d+\.\d+$")) version = version[(version.IndexOf('.')+1)..];
            if (name == "Git") version = version.Replace(".windows.",".");
            if (name=="Microsoft Edge" && System.Runtime.InteropServices.RuntimeInformation.OSArchitecture != System.Runtime.InteropServices.Architecture.X64) return new(EdgeSite);
            return Program(name);
        }
        if (win11 && prime && entry.Model.StartsWith("VEN_10EC&DEV_8125&",StringComparison.OrdinalIgnoreCase))
            return Page(Asus+"helpdesk_download/",@"Realtek RTL8125 LAN driver v([\d.]+) for Windows 11 64-bit");
        if (win11 && prime && name == "Realtek High Definition Audio" && entry.Model.Contains("VEN_10EC&"))
            return Page(Asus+"helpdesk_download/",@"Realtek Audio Driver v([\d.]+) for Windows 11 64-bit");
        var (series,product) = name switch
        {
            "NVIDIA GeForce RTX 5080" => (131,1065),
            "NVIDIA GeForce RTX 5070 Ti" => (131,1068),
            "NVIDIA GeForce RTX 4080" => (127,999),
            "NVIDIA GeForce RTX 3090" => (120,930),
            _ => (0,0)
        };
        if (win11 && product != 0 && Regex.IsMatch(version,@"^\d+\.\d+\.\d{2}\.\d{4}$"))
        {
            var digits = version.Replace(".","");
            version = digits[^5..].Insert(3,".");
            name += " · Game Ready";
            return new(Nvidia,"https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php?func=DriverManualLookup&psid="+series+"&pfid="+product+"&osID=135&languageCode=1033&isWHQL=1&dch=1&sort1=0&numberOfResults=1",
                body => Json(body,r => {
                    var d=r.GetProperty("IDS")[0].GetProperty("downloadInfo");
                    return d.GetProperty("IsWHQL").GetString()=="1" && d.GetProperty("IsBeta").GetString()=="0" &&
                        d.GetProperty("IsCRD").GetString()=="0" ? d.GetProperty("Version").GetString() : "";
                }));
        }
        return Vendor(entry.Vendor);
    }

    internal static async Task<MaintenanceReport> CheckAsync(MachineItem[] items, Func<string,CancellationToken,Task<string>> fetch,
        bool win11, CancellationToken ct)
    {
        var board = items.SingleOrDefault(x => x.Kind=="BIOS");
        var prime = board?.Name.Trim()=="PRIME B650M-A II" && board.Vendor.StartsWith("ASUSTeK",StringComparison.OrdinalIgnoreCase);
        var amdCards=items.Where(i=>i.Kind=="Device" && i.Name.StartsWith("AMD Radeon RX ")).ToArray();
        var amd=amdCards.Length==1 && win11 ? amdCards[0].Name switch
        {
            "AMD Radeon RX 5700 XT" => "5000-series/amd-radeon-rx-5700-xt",
            "AMD Radeon RX 9060" => "9000-series/amd-radeon-rx-9060",
            "AMD Radeon RX 9060 XT" => "9000-series/amd-radeon-rx-9060-xt",
            _ => null
        } : null;
        var requests = new Dictionary<string,Task<string>>();
        var pending = new List<Task<AppUpgrade>>();
        int skipped = 0;
        foreach (var item in items.Distinct())
        {
            ct.ThrowIfCancellationRequested();
            var name=item.Name.Trim();
            var version=item.Version.Trim();
            var source=Identify(item,prime,win11,ref name,ref version);
            bool hardware = item.Kind != "App" || name is "AMD Software" or "AMD Chipset Software";
            if (amd!=null && (item==amdCards[0] || name=="AMD Software"))
            {
                var site=Amd+"/graphics/radeon-rx/radeon-rx-"+amd+".html";
                source=item.Kind=="Device" ? new Source(site) : Page(site,
                    @"Windows 11 - 64-Bit Edition (?:(?!Windows 10).){0,1400}?Adrenalin Edition Revision Number Adrenalin (\d+\.\d+\.\d+) WHQL \(Recommended\)");
            }
            if (source == null && !hardware) { skipped++; continue; }
            pending.Add(Read(name,version,hardware,source));
        }
        return new((await Task.WhenAll(pending)).ToList(),skipped);

        async Task<AppUpgrade> Read(string name,string version,bool hardware,Source? source)
        {
            string latest="";
            if (source?.Feed is {} url && source.Extract != null)
            {
                try
                {
                    if (!requests.TryGetValue(url,out var request)) requests[url]=request=fetch(url,ct);
                    var body=await request;
                    latest=await Task.Run(()=>source.Extract(body),ct);
                    if (AppUpgrade.Compare("0",latest) == null) latest="";
                }
                catch (Exception) when (!ct.IsCancellationRequested) { latest=""; }
            }
            ct.ThrowIfCancellationRequested();
            return new(name,version,latest,source?.Site ?? "",hardware);
        }
    }

    internal sealed record Package(string Version,string Url,string Hash,long Size);
    internal static Package Edge(string body)
    {
        using var doc=JsonDocument.Parse(body);
        var release=doc.RootElement.EnumerateArray().Single(p=>p.GetProperty("Product").GetString()=="Stable")
            .GetProperty("Releases").EnumerateArray().Where(r=>r.GetProperty("Platform").GetString()=="Windows" &&
                r.GetProperty("Architecture").GetString()=="x64").OrderByDescending(r=>Version.Parse(r.GetProperty("ProductVersion").GetString()!)).First();
        var file=release.GetProperty("Artifacts").EnumerateArray().Single(f=>f.GetProperty("ArtifactName").GetString()=="msi");
        var url=file.GetProperty("Location").GetString()!;
        var hash=file.GetProperty("Hash").GetString()!;
        var size=file.GetProperty("SizeInBytes").GetInt64();
        if (file.GetProperty("HashAlgorithm").GetString()!="SHA256" || !Regex.IsMatch(hash,@"\A[A-Fa-f0-9]{64}\z") ||
            size is < 1 or > 536870912 || !Regex.IsMatch(url,@"\Ahttps://msedge\.sf\.dl\.delivery\.mp\.microsoft\.com/filestreamingservice/files/[a-f0-9-]{36}/MicrosoftEdgeEnterpriseX64\.msi\z"))
            throw new InvalidDataException();
        return new(release.GetProperty("ProductVersion").GetString()!,url,hash,size);
    }

    internal static bool Supports(string id,string site) => (id,site) switch
    {
        ("Microsoft Edge",EdgeSite) or ("GitHub CLI","https://github.com/cli/cli/releases/latest")
            or ("Node.js","https://nodejs.org/en/download") => true,
        _ => false
    };

    internal static async Task<Package> PackageAsync(AppUpgrade app,Func<string,CancellationToken,Task<string>> fetch,CancellationToken ct)
    {
        if (!app.Eligible || !Regex.IsMatch(app.Available,@"\A\d+\.\d+\.\d+(?:\.\d+)?\z")) throw new InvalidDataException();
        if (app.Id=="Microsoft Edge") return Edge(await fetch(EdgeFeed,ct));
        var version=app.Available;
        if (app.Id=="GitHub CLI")
        {
            using var doc=JsonDocument.Parse(await fetch("https://api.github.com/repos/cli/cli/releases/latest",ct));
            var release=doc.RootElement;
            var filename=$"gh_{version}_windows_amd64.msi";
            var url=$"https://github.com/cli/cli/releases/download/v{version}/{filename}";
            if (release.GetProperty("tag_name").GetString()!="v"+version || release.GetProperty("prerelease").GetBoolean() ||
                release.GetProperty("draft").GetBoolean()) throw new InvalidDataException();
            var asset=release.GetProperty("assets").EnumerateArray().Single(x=>x.GetProperty("name").GetString()==filename);
            var size=asset.GetProperty("size").GetInt64();
            var digest=asset.GetProperty("digest").GetString()!;
            if (asset.GetProperty("browser_download_url").GetString()!=url || size is <1 or >536870912 ||
                !Regex.IsMatch(digest,@"\Asha256:[0-9a-fA-F]{64}\z")) throw new InvalidDataException();
            return new(version,url,digest[7..],size);
        }
        if (app.Id!="Node.js" || Version.Parse(app.Installed).Major!=Version.Parse(version).Major) throw new InvalidDataException();
        var root=$"https://nodejs.org/dist/v{version}/";
        var msi=$"node-v{version}-x64.msi";
        var sums=await fetch(root+"SHASUMS256.txt",ct);
        var hash=Regex.Matches(sums,@"(?m)^([a-fA-F0-9]{64})  "+Regex.Escape(msi)+@"\r?$").Single().Groups[1].Value;
        return new(version,root+msi,hash,0);
    }

    internal static async Task<HttpResponseMessage> DownloadAsync(Package package,CancellationToken ct)
    {
        var response=await Client.GetAsync(package.Url,HttpCompletionOption.ResponseHeadersRead,ct);
        if (package.Url.StartsWith("https://github.com/cli/cli/releases/download/",StringComparison.Ordinal)
            && response.StatusCode==HttpStatusCode.Found && response.Headers.Location is {IsAbsoluteUri:true,
                Scheme:"https",Host:"release-assets.githubusercontent.com",IsDefaultPort:true,UserInfo:""} target)
        {
            response.Dispose();
            return await Client.GetAsync(target,HttpCompletionOption.ResponseHeadersRead,ct);
        }
        return response;
    }

    internal static async Task<string> InstallAsync(AppUpgrade app,Func<bool> allowed,CancellationToken ct)
    {
        var skipped=$"No se instaló {app.Id}. Revisá permisos, versión y aplicaciones abiertas.";
        var (processName,signer)=app.Id switch
        {
            "Node.js"=>("node","OpenJS Foundation"),
            "GitHub CLI"=>("gh","GitHub, Inc."),
            "Microsoft Edge"=>("msedge","Microsoft Corporation"),
            _=>throw new InvalidDataException()
        };
        bool Ready()
        {
            var processes=Process.GetProcessesByName(processName);
            foreach(var process in processes) process.Dispose();
            return processes.Length==0 && allowed();
        }
        async Task<string?> Installed() => (await AjaxMaintenance.InventoryAsync(ct)).SingleOrDefault(i=>i.Kind=="App" && i.Name==app.Id && i.Model=="native")?.Version;
        if (!Ready() || await Installed()!=app.Installed || System.Runtime.InteropServices.RuntimeInformation.OSArchitecture!=System.Runtime.InteropServices.Architecture.X64) return skipped;
        var package=await PackageAsync(app,FetchAsync,ct);
        if (package.Version!=app.Available || !Ready()) return skipped;
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".msi");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        var token=timeout.Token;
        await using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,FileOptions.Asynchronous);
        try
        {
            using var response=await DownloadAsync(package,token);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is not long length || length is <1 or >536870912 ||
                package.Size!=0 && package.Size!=length) return skipped;
            await response.Content.CopyToAsync(output,token);
            await output.DisposeAsync();
            // Verify after reopening with a read-only handle kept until the installer exits.
            await using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,81920,FileOptions.Asynchronous);
            if (file.Length!=length || !Convert.ToHexString(await SHA256.HashDataAsync(file,token)).Equals(package.Hash,StringComparison.OrdinalIgnoreCase)) return skipped;
            var signature=await AjaxMaintenance.ReadAsync("""
                $s=Get-AuthenticodeSignature -LiteralPath $env:FORJA_PACKAGE
                if ($s.Status -eq 'Valid') {$s.SignerCertificate.GetNameInfo('SimpleName',$false)}
                """,token,path);
            if (signature!=signer || await Installed()!=app.Installed || !Ready()) return skipped;
            token.ThrowIfCancellationRequested();
            var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"msiexec.exe")) {UseShellExecute=false};
            foreach (var arg in new[]{"/i",path,"/qn","/norestart","MSIRESTARTMANAGERCONTROL=Disable"}) start.ArgumentList.Add(arg);
            using var install=Process.Start(start) ?? throw new IOException();
            await install.WaitForExitAsync();
            if (install.ExitCode==3010) return $"{app.Id} requiere un reinicio pendiente. No se reinició el equipo.";
            return install.ExitCode==0 && await Installed()==package.Version ? $"{app.Id} actualizado a {package.Version}." : $"No se pudo confirmar la actualización de {app.Id}.";
        }
        finally { await output.DisposeAsync(); File.Delete(path); }
    }
}
