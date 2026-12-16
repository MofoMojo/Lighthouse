using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace Lighthouse.Core.Updates;

public sealed class ReleaseInfo
{
    public Version Version { get; init; } = new(0, 0, 0);
    public string TagName { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Notes { get; init; } = string.Empty;
    public string HtmlUrl { get; init; } = string.Empty;
    public string? SetupAssetUrl { get; init; }
    public string? PortableZipUrl { get; init; }
    public string? SlimZipUrl { get; init; }
}

public static class GitHubReleaseUpdater
{
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/MofoMojo/Lighthouse/releases/latest";

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Lighthouse-App/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static Version GetCurrentVersion()
    {
        var v = Assembly.GetEntryAssembly()?.GetName().Version;
        return v == null ? new Version(0, 0, 0) : new Version(v.Major, v.Minor, Math.Max(0, v.Build));
    }

    public static Version? ParseVersion(string? tagName)
    {
        if (string.IsNullOrWhiteSpace(tagName)) return null;
        var clean = tagName.Trim().TrimStart('v', 'V');
        var dashIdx = clean.IndexOf('-');
        if (dashIdx > 0) clean = clean[..dashIdx];
        return Version.TryParse(clean, out var parsed) ? parsed : null;
    }

    public static bool IsUpdateAvailable(Version current, Version latest)
    {
        var cur = new Version(current.Major, Math.Max(0, current.Minor), Math.Max(0, current.Build), Math.Max(0, current.Revision));
        var lat = new Version(latest.Major, Math.Max(0, latest.Minor), Math.Max(0, latest.Build), Math.Max(0, latest.Revision));
        return lat > cur;
    }

    public static ReleaseInfo? ParseReleaseJson(string json, Version currentVersion)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (root.TryGetProperty("draft", out var draftProp) && draftProp.GetBoolean())
            return null;

        var tag = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() ?? "" : "";
        var latestVer = ParseVersion(tag);
        if (latestVer == null || !IsUpdateAvailable(currentVersion, latestVer))
            return null;

        var title = root.TryGetProperty("name", out var nameProp) ? nameProp.GetString() ?? tag : tag;
        var notes = root.TryGetProperty("body", out var bodyProp) ? bodyProp.GetString() ?? "" : "";
        var htmlUrl = root.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() ?? "" : "";

        string? setupUrl = null;
        string? portableUrl = null;
        string? slimUrl = null;

        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var aName) ? aName.GetString() ?? "" : "";
                var dl = asset.TryGetProperty("browser_download_url", out var aUrl) ? aUrl.GetString() : null;
                if (string.IsNullOrWhiteSpace(dl)) continue;

                if (name.EndsWith("-Setup.exe", StringComparison.OrdinalIgnoreCase))
                    setupUrl = dl;
                else if (name.Contains("-portable-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    portableUrl = dl;
                else if (name.Contains("-slim-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    slimUrl = dl;
            }
        }

        return new ReleaseInfo
        {
            Version = latestVer,
            TagName = tag,
            Title = string.IsNullOrWhiteSpace(title) ? tag : title,
            Notes = notes,
            HtmlUrl = htmlUrl,
            SetupAssetUrl = setupUrl,
            PortableZipUrl = portableUrl,
            SlimZipUrl = slimUrl
        };
    }

    public static async Task<ReleaseInfo?> CheckForUpdateAsync(Version? currentVersion = null, CancellationToken ct = default)
    {
        var cur = currentVersion ?? GetCurrentVersion();
        using var resp = await Http.GetAsync(LatestReleaseApiUrl, ct);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(ct);
        return ParseReleaseJson(json, cur);
    }

    public static bool IsInstalledCopy()
    {
        var baseDir = AppContext.BaseDirectory;
        return File.Exists(Path.Combine(baseDir, "unins000.exe")) ||
               File.Exists(Path.Combine(baseDir, "unins001.exe"));
    }

    /// <summary>
    /// Downloads the matching release asset and starts the upgrade process.
    /// Returns true if the caller should shut down immediately so the installer/updater can replace Lighthouse.exe.
    /// </summary>
    public static async Task<bool> DownloadAndLaunchUpgradeAsync(
        ReleaseInfo release,
        Action<string>? onStatus = null,
        CancellationToken ct = default)
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"lighthouse-update-{release.Version}");
        Directory.CreateDirectory(tempRoot);

        // 1. Installed via Inno Setup -> download Setup.exe and run silent upgrade + guaranteed relaunch
        if (IsInstalledCopy() && !string.IsNullOrWhiteSpace(release.SetupAssetUrl))
        {
            onStatus?.Invoke($"Downloading installer v{release.Version}…");
            var setupPath = Path.Combine(tempRoot, $"Lighthouse-v{release.Version}-Setup.exe");
            await DownloadFileAsync(release.SetupAssetUrl, setupPath, ct);

            onStatus?.Invoke("Launching installer…");
            var exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory.TrimEnd('\\', '/'), "Lighthouse.exe");
            var appDir = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory.TrimEnd('\\', '/');
            var pid = Environment.ProcessId;
            var scriptPath = Path.Combine(tempRoot, "run-installer-update.ps1");
            var logPath = Path.Combine(Path.GetTempPath(), "lighthouse-last-update.log");

            var script = $@"
$log = ""{logPath}""
""$(Get-Date -Format o) Waiting for PID {pid}"" | Out-File -FilePath $log -Encoding UTF8
$pidToWait = {pid}
while (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue) {{ Start-Sleep -Milliseconds 200 }}
Start-Sleep -Milliseconds 500
""$(Get-Date -Format o) Running Setup.exe"" | Add-Content -Path $log
$p = Start-Process -FilePath ""{setupPath}"" -ArgumentList ""/SILENT /CLOSEAPPLICATIONS /NORESTART"" -PassThru -Wait
""$(Get-Date -Format o) Setup.exe exited with $($p.ExitCode)"" | Add-Content -Path $log
Start-Sleep -Milliseconds 400
""$(Get-Date -Format o) Relaunching {exePath}"" | Add-Content -Path $log
Start-Process -FilePath ""{exePath}"" -WorkingDirectory ""{appDir}""
Start-Sleep -Seconds 2
Remove-Item -Path ""{tempRoot}"" -Recurse -Force -ErrorAction SilentlyContinue
";
            File.WriteAllText(scriptPath, script);

            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
                WorkingDirectory = Path.GetTempPath(),
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
            return true;
        }

        // 2. Portable / Slim zip -> download, extract, and swap via detached PowerShell script after exit
        var zipUrl = !string.IsNullOrWhiteSpace(release.PortableZipUrl)
            ? release.PortableZipUrl
            : release.SlimZipUrl;

        if (!string.IsNullOrWhiteSpace(zipUrl))
        {
            onStatus?.Invoke($"Downloading Lighthouse v{release.Version}…");
            var zipPath = Path.Combine(tempRoot, $"Lighthouse-v{release.Version}.zip");
            var extractDir = Path.Combine(tempRoot, "extracted");
            await DownloadFileAsync(zipUrl, zipPath, ct);

            onStatus?.Invoke("Extracting update…");
            if (Directory.Exists(extractDir)) Directory.Delete(extractDir, recursive: true);
            ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);

            var targetDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
            var exePath = Environment.ProcessPath ?? Path.Combine(targetDir, "Lighthouse.exe");
            var pid = Environment.ProcessId;
            var scriptPath = Path.Combine(tempRoot, "apply-update.ps1");
            var logPath = Path.Combine(Path.GetTempPath(), "lighthouse-last-update.log");

            var script = $@"
$log = ""{logPath}""
""$(Get-Date -Format o) Waiting for PID {pid}"" | Out-File -FilePath $log -Encoding UTF8
$pidToWait = {pid}
while (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue) {{ Start-Sleep -Milliseconds 200 }}
Start-Sleep -Milliseconds 500
""$(Get-Date -Format o) Copying files to {targetDir}"" | Add-Content -Path $log
Copy-Item -Path ""{extractDir}\*"" -Destination ""{targetDir}"" -Recurse -Force
Start-Sleep -Milliseconds 300
""$(Get-Date -Format o) Relaunching {exePath}"" | Add-Content -Path $log
Start-Process -FilePath ""{exePath}"" -WorkingDirectory ""{targetDir}""
Start-Sleep -Seconds 2
Remove-Item -Path ""{tempRoot}"" -Recurse -Force -ErrorAction SilentlyContinue
";
            File.WriteAllText(scriptPath, script);

            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
                WorkingDirectory = Path.GetTempPath(),
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
            return true;
        }

        // 3. Fallback: open the GitHub Release page
        if (!string.IsNullOrWhiteSpace(release.HtmlUrl))
        {
            Process.Start(new ProcessStartInfo { FileName = release.HtmlUrl, UseShellExecute = true });
        }
        return false;
    }

    private static async Task DownloadFileAsync(string url, string destPath, CancellationToken ct)
    {
        using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        await using var src = await resp.Content.ReadAsStreamAsync(ct);
        await using var dst = File.Create(destPath);
        await src.CopyToAsync(dst, ct);
    }
}
