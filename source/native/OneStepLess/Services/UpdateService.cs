using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OneStepLess.Services;

public sealed class UpdateInfo
{
    public required string TagName { get; init; }
    public required string Version { get; init; }
    public required string DownloadUrl { get; init; }
    public required string AssetName { get; init; }
    public string? Sha256SumsUrl { get; init; }
}

/// <summary>更新检查结果：区分「检查失败」和「检查成功但没有新版本」。</summary>
public sealed record UpdateCheckResult(bool Ok, UpdateInfo? Info = null, string? Error = null);

/// <summary>
/// 检查 GitHub Releases 的最新版本并驱动静默升级。
/// 依赖 GitHub 公开 API（无需 token），升级走 Inno Setup 静默参数。
/// </summary>
public static class UpdateService
{
    private const string Owner = "nohn3043-arch";
    private const string Repo = "One-step-less";
    private const string LatestApi = "https://api.github.com/repos/" + Owner + "/" + Repo + "/releases/latest";

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("OneStepLess/1.0 (update-check)");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static Version CurrentVersion => typeof(UpdateService).Assembly.GetName().Version ?? new Version(1, 0, 0, 0);

    /// <summary>查询最新 Release。Ok=false 表示网络/接口/解析失败；Ok=true 且 Info=null 表示已是最新版本。</summary>
    public static async Task<UpdateCheckResult> CheckLatestAsync()
    {
        try
        {
            using var response = await Http.GetAsync(LatestApi).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return new(false, null, "HTTP " + (int)response.StatusCode);

            await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            var release = await JsonSerializer.DeserializeAsync<GitHubRelease>(stream).ConfigureAwait(false);
            if (release == null || string.IsNullOrWhiteSpace(release.TagName))
                return new(false, null, "Release 信息为空");

            var newest = ParseVersion(release.TagName);
            if (newest == null)
                return new(false, null, "无法解析版本号：" + release.TagName);
            if (newest <= CurrentVersion)
                return new(true, null);

            var assets = release.Assets ?? new List<GitHubAsset>();
            var asset = assets.FirstOrDefault(a =>
                !string.IsNullOrWhiteSpace(a.Name) && a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
            if (asset == null || string.IsNullOrWhiteSpace(asset.BrowserDownloadUrl))
                return new(false, null, "未找到安装包资产");

            var sumAsset = assets.FirstOrDefault(a =>
                string.Equals(a.Name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(a.BrowserDownloadUrl));

            return new(true, new UpdateInfo
            {
                TagName = release.TagName,
                Version = newest.ToString(3),
                DownloadUrl = asset.BrowserDownloadUrl,
                AssetName = asset.Name!,
                Sha256SumsUrl = sumAsset?.BrowserDownloadUrl,
            });
        }
        catch (Exception ex)
        {
            return new(false, null, ex.Message);
        }
    }

    /// <summary>下载安装包到临时目录并校验（若 Release 提供 SHA256SUMS.txt），返回本地路径；失败返回 null。</summary>
    public static async Task<string?> DownloadAsync(UpdateInfo info, IProgress<double>? progress = null)
    {
        var target = "";
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "one-step-less-update");
            Directory.CreateDirectory(dir);
            var fileName = Path.GetFileName(info.AssetName);
            if (string.IsNullOrWhiteSpace(fileName)) return null;
            target = Path.Combine(dir, fileName);

            using var response = await Http.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;

            var total = response.Content.Headers.ContentLength ?? -1;
            await using (var src = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            await using (var dst = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            {
                var buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await src.ReadAsync(buffer).ConfigureAwait(false)) > 0)
                {
                    await dst.WriteAsync(buffer.AsMemory(0, read)).ConfigureAwait(false);
                    done += read;
                    if (total > 0) progress?.Report((double)done / total);
                }
            }

            if (!string.IsNullOrWhiteSpace(info.Sha256SumsUrl))
            {
                var verified = await VerifySha256Async(target, fileName, info.Sha256SumsUrl!).ConfigureAwait(false);
                if (!verified)
                {
                    TryDelete(target);
                    return null;
                }
            }
            return target;
        }
        catch
        {
            TryDelete(target);
            return null;
        }
    }

    private static async Task<bool> VerifySha256Async(string filePath, string assetName, string sumsUrl)
    {
        try
        {
            var text = await Http.GetStringAsync(sumsUrl).ConfigureAwait(false);
            string? expected = null;
            foreach (var rawLine in text.Split('\n'))
            {
                var line = rawLine.Trim();
                if (line.Length == 0) continue;
                var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2) continue;
                var name = parts[1].TrimStart('*').Trim();
                if (string.Equals(Path.GetFileName(name), assetName, StringComparison.OrdinalIgnoreCase))
                {
                    expected = parts[0].Trim();
                    break;
                }
            }
            if (string.IsNullOrWhiteSpace(expected)) return false;

            await using var stream = File.OpenRead(filePath);
            var actual = Convert.ToHexString(await SHA256.HashDataAsync(stream).ConfigureAwait(false));
            return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static void TryDelete(string path)
    {
        try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); } catch { }
    }

    /// <summary>下载完成后由主窗口登记；主窗口与消息循环完全退出后由 App.OnExit 启动安装器。</summary>
    public static string? PendingInstallerPath { get; set; }

    /// <summary>
    /// 在应用退出流程中调用：用隐藏的 cmd 延迟约 1 秒再启动 Inno Setup 静默安装，
    /// 确保当前进程已经释放安装目录里的 exe，再执行覆盖安装。
    /// </summary>
    public static void LaunchPendingInstaller()
    {
        var installerPath = PendingInstallerPath;
        PendingInstallerPath = null;
        if (string.IsNullOrWhiteSpace(installerPath) || !File.Exists(installerPath)) return;

        var installDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        var arguments = string.Format(
            "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /DIR=\"{0}\" /SP-",
            installDir);
        var cmd = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");
        var script = "ping -n 3 127.0.0.1 >nul & start \"\" \"" + installerPath + "\" " + arguments;
        var psi = new ProcessStartInfo
        {
            FileName = cmd,
            Arguments = "/d /s /c \"" + script + "\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        Process.Start(psi);
    }

    private static Version? ParseVersion(string tag)
    {
        var text = tag.Trim();
        if (text.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            text = text[1..];
        var parts = text.Split('.');
        if (parts.Length is < 2 or > 4) return null;
        var numbers = new List<int>();
        foreach (var part in parts)
        {
            if (!int.TryParse(part, out var n) || n < 0) return null;
            numbers.Add(n);
        }
        while (numbers.Count < 3) numbers.Add(0);
        return new Version(numbers[0], numbers[1], numbers[2]);
    }

    private sealed class GitHubRelease
    {
        [JsonPropertyName("tag_name")] public string? TagName { get; set; }

        [JsonPropertyName("assets")] public List<GitHubAsset>? Assets { get; set; }
    }

    private sealed class GitHubAsset
    {
        [JsonPropertyName("name")] public string? Name { get; set; }

        [JsonPropertyName("browser_download_url")] public string? BrowserDownloadUrl { get; set; }
    }
}
