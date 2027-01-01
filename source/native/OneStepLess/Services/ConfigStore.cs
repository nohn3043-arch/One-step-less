using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using OneStepLess.Models;

namespace OneStepLess.Services;

public sealed class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public ConfigStore()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(appData))
            appData = Environment.GetEnvironmentVariable("APPDATA") ?? Path.GetTempPath();

        DataDir = Path.Combine(appData, "one-step-less");
        // 一次性迁移：本应用原名 ai-workbench（数据目录 %APPDATA%\ai-workbench）。
        // 首次以新名启动且新目录还不存在时，把旧目录整体搬过来；搬不动（占用/权限）
        // 就跳过，新目录按空配置初始化，不阻塞启动。
        var legacyDir = Path.Combine(appData, "ai" + "-workbench");
        if (!Directory.Exists(DataDir) && Directory.Exists(legacyDir))
        {
            try { Directory.Move(legacyDir, DataDir); } catch { }
        }
        IconsDir = Path.Combine(DataDir, "icons");
        WebViewDir = Path.Combine(DataDir, "webview2");
        SettingsPath = Path.Combine(DataDir, "window-state.json");
        SigninStatePath = Path.Combine(DataDir, "signin-state.json");
        SigninCatalogPath = Path.Combine(DataDir, "signin-sites.json");
        ConfigPath = Path.Combine(DataDir, "apps.json");
        WebAppsPath = Path.Combine(DataDir, "web-apps.json");
        WebIconsDir = Path.Combine(DataDir, "web-icons");
        WebSigninStatePath = Path.Combine(DataDir, "web-signin-state.json");

        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory(IconsDir);
        Directory.CreateDirectory(WebViewDir);
        Directory.CreateDirectory(WebIconsDir);
    }

    public string DataDir { get; }
    public string ConfigPath { get; }
    public string IconsDir { get; }
    public string WebViewDir { get; }
    public string SettingsPath { get; }
    public string SigninStatePath { get; }
    public string SigninCatalogPath { get; }

    /// <summary>Web-AI 模块的网页清单（与桌面应用清单分开存放）。</summary>
    public string WebAppsPath { get; }

    /// <summary>Web-AI 卡片的用户自定义图标目录。</summary>
    public string WebIconsDir { get; }

    /// <summary>网页签到状态（按天保存）。</summary>
    public string WebSigninStatePath { get; }

    public List<AppEntry> Load()
    {
        SeedIfMissing();
        try
        {
            if (!File.Exists(ConfigPath)) return new List<AppEntry>();
            var json = File.ReadAllText(ConfigPath, Encoding.UTF8);
            var data = JsonSerializer.Deserialize<AppsFile>(json, JsonOptions);
            var apps = data?.Apps ?? new List<AppEntry>();
            foreach (var app in apps)
            {
                if (string.IsNullOrWhiteSpace(app.Id)) app.Id = Guid.NewGuid().ToString();
                app.ProcNames ??= new List<string>();
            }
            return apps;
        }
        catch
        {
            return new List<AppEntry>();
        }
    }

    public void Save(IEnumerable<AppEntry> apps)
    {
        Directory.CreateDirectory(DataDir);
        var data = new AppsFile { Apps = apps.ToList() };
        var json = JsonSerializer.Serialize(data, JsonOptions);
        var temp = ConfigPath + ".tmp";
        File.WriteAllText(temp, json, new UTF8Encoding(false));
        File.Move(temp, ConfigPath, true);
    }

    private void SeedIfMissing()
    {
        if (File.Exists(ConfigPath)) return;
        var seed = Path.Combine(AppContext.BaseDirectory, "Assets", "apps.json");
        try
        {
            if (File.Exists(seed))
                File.Copy(seed, ConfigPath, false);
            else
                File.WriteAllText(ConfigPath, "{\n  \"apps\": []\n}\n", new UTF8Encoding(false));
        }
        catch
        {
            // 首次运行写不进去时留空清单，不阻塞界面
        }
    }
}
