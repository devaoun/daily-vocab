using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Windows;

namespace DailyVocab;

public sealed record ReleaseUpdateInfo(string Version, string ReleaseNotes, string DownloadUrl, string AssetName);

public static class Updater
{
    public const string GitHubRepo = "devaoun/daily-vocab";

    private static readonly HttpClient Http = CreateHttpClient();

    public static ReleaseUpdateInfo? AvailableUpdate { get; private set; }
    public static event Action? UpdateAvailableChanged;
    private static string? _lastETag;
    private static DateTime _lastSilentCheckUtc = DateTime.MinValue;
    private static int _checking;

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DailyVocab-Updater/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static string CurrentVersionString
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v is null ? "0.1.0" : $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
        }
    }

    public static async Task<ReleaseUpdateInfo?> CheckForUpdateAsync(bool silent)
    {
        if (string.IsNullOrWhiteSpace(GitHubRepo))
        {
            if (!silent)
                AppModal.ShowInfo(null, "ตรวจสอบอัปเดต", "ยังไม่ได้ตั้งค่า GitHub Repository สำหรับเช็กอัปเดตครับ");
            return null;
        }

        if (silent && (DateTime.UtcNow - _lastSilentCheckUtc) < TimeSpan.FromSeconds(45))
            return AvailableUpdate;

        if (Interlocked.CompareExchange(ref _checking, 1, 0) != 0)
            return AvailableUpdate;

        try
        {
            var url = $"https://api.github.com/repos/{GitHubRepo.Trim()}/releases/latest";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (silent && !string.IsNullOrWhiteSpace(_lastETag))
                req.Headers.TryAddWithoutValidation("If-None-Match", _lastETag);

            using var resp = await Http.SendAsync(req);
            if (resp.StatusCode == System.Net.HttpStatusCode.NotModified)
            {
                _lastSilentCheckUtc = DateTime.UtcNow;
                return AvailableUpdate;
            }

            resp.EnsureSuccessStatusCode();
            if (resp.Headers.TryGetValues("ETag", out var etags))
                _lastETag = etags.FirstOrDefault();
            _lastSilentCheckUtc = DateTime.UtcNow;

            var json = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var tag = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? "").Trim() : "";
            var cleanTag = tag.TrimStart('v', 'V').Split('-')[0];
            if (!Version.TryParse(cleanTag, out var latestVer))
            {
                if (!silent)
                    AppModal.ShowInfo(null, "ตรวจสอบอัปเดต", "ไม่พบข้อมูลเวอร์ชันล่าสุดบน GitHub Releases");
                return null;
            }

            var currentVer = Version.Parse(CurrentVersionString);
            if (latestVer <= currentVer)
            {
                AvailableUpdate = null;
                UpdateAvailableChanged?.Invoke();
                if (!silent)
                    AppModal.ShowInfo(null, "ตรวจสอบอัปเดต", $"คุณใช้เวอร์ชันล่าสุดอยู่แล้วครับ (v{CurrentVersionString})");
                return null;
            }

            string? downloadUrl = null;
            string assetName = "";
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? "") : "";
                    var dl = asset.TryGetProperty("browser_download_url", out var dEl) ? dEl.GetString() : null;
                    if (string.IsNullOrWhiteSpace(dl)) continue;
                    if (name.Equals("DailyVocab.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        downloadUrl = dl;
                        assetName = name;
                        break;
                    }
                    if (name.Equals("DailyVocab-Setup.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        downloadUrl = dl;
                        assetName = name;
                    }
                    else if (downloadUrl is null && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        downloadUrl = dl;
                        assetName = name;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(downloadUrl))
            {
                if (!silent)
                    AppModal.ShowInfo(null, "ตรวจสอบอัปเดต", $"พบเวอร์ชันใหม่ v{latestVer} แต่ยังไม่มีไฟล์ Setup (.exe) แนบไว้ใน Release");
                return null;
            }

            var body = root.TryGetProperty("body", out var bodyEl) ? (bodyEl.GetString() ?? "").Trim() : "";
            if (string.IsNullOrWhiteSpace(body))
                body = "• อัปเดตเวอร์ชันใหม่ล่าสุด ปรับปรุงประสิทธิภาพและความเสถียร";

            var info = new ReleaseUpdateInfo(latestVer.ToString(), body, downloadUrl, assetName);
            AvailableUpdate = info;
            UpdateAvailableChanged?.Invoke();
            return info;
        }
        catch (Exception ex)
        {
            if (silent) return null;
            AppModal.ShowInfo(null, "ตรวจสอบอัปเดต", $"ไม่สามารถเชื่อมต่อเพื่อตรวจสอบอัปเดตได้:\n{ex.Message}", AppModal.ModalKind.Warning);
            return null;
        }
        finally
        {
            Interlocked.Exchange(ref _checking, 0);
        }
    }

    public static async Task DownloadAndInstallAsync(ReleaseUpdateInfo info, IProgress<double>? progress = null)
    {
        bool isDirectExe = info.AssetName.Equals("DailyVocab.exe", StringComparison.OrdinalIgnoreCase);
        var downloadPath = isDirectExe
            ? Path.Combine(Path.GetTempPath(), $"DailyVocab-v{info.Version}.exe")
            : Path.Combine(Path.GetTempPath(), "DailyVocab-Setup.exe");

        using var resp = await Http.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead);
        resp.EnsureSuccessStatusCode();

        long totalBytes = resp.Content.Headers.ContentLength ?? -1;
        await using var src = await resp.Content.ReadAsStreamAsync();
        await using (var dst = File.Create(downloadPath))
        {
            var buf = new byte[81920];
            long readTotal = 0;
            int read;
            while ((read = await src.ReadAsync(buf)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, read));
                readTotal += read;
                if (totalBytes > 0)
                    progress?.Report((double)readTotal / totalBytes * 100.0);
            }
        }

        var currentExe = Environment.ProcessPath;
        if (isDirectExe && !string.IsNullOrWhiteSpace(currentExe))
        {
            LaunchSelfSwapper(Environment.ProcessId, downloadPath, currentExe);
        }
        else
        {
            Process.Start(new ProcessStartInfo(downloadPath) { UseShellExecute = true });
        }

        System.Windows.Application.Current.Shutdown();
    }

    private static void LaunchSelfSwapper(int pid, string stagedExe, string targetExe)
    {
        var script = $@"
$ErrorActionPreference = 'SilentlyContinue'
Wait-Process -Id {pid} -Timeout 15
for ($i = 0; $i -lt 15; $i++) {{
    try {{
        Move-Item -LiteralPath '{stagedExe.Replace("'", "''")}' -Destination '{targetExe.Replace("'", "''")}' -Force -ErrorAction Stop
        break
    }} catch {{
        Start-Sleep -Milliseconds 300
    }}
}}
Start-Process -FilePath '{targetExe.Replace("'", "''")}'
";
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
        Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -WindowStyle Hidden -EncodedCommand {encoded}")
        {
            CreateNoWindow = true,
            UseShellExecute = false
        });
    }
}
