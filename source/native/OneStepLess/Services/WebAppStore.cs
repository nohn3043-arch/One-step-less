using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using OneStepLess.Models;

namespace OneStepLess.Services;

/// <summary>Web-AI 网页清单的读写。首次运行从 Assets\web-apps.json 播种到用户目录。</summary>
public sealed class WebAppStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _path;

    public WebAppStore(string path) => _path = path;

    public string Path => _path;

    public List<WebSite> Load()
    {
        SeedIfMissing();
        try
        {
            if (!File.Exists(_path)) return new List<WebSite>();
            var json = File.ReadAllText(_path, Encoding.UTF8);
            var data = JsonSerializer.Deserialize<WebSitesFile>(json, JsonOptions);
            var sites = data?.Sites ?? new List<WebSite>();
            foreach (var site in sites)
            {
                if (string.IsNullOrWhiteSpace(site.Id))
                    site.Id = "web-" + Guid.NewGuid().ToString("N")[..8];
            }
            // 保留 enabled=false 的条目，避免保存时把用户临时隐藏的网页丢掉；界面上再过滤。
            return sites;
        }
        catch
        {
            return new List<WebSite>();
        }
    }

    public void Save(IEnumerable<WebSite> sites)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_path)!);
        var json = JsonSerializer.Serialize(new WebSitesFile { Sites = sites.ToList() }, JsonOptions);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, json, new UTF8Encoding(false));
        File.Move(temp, _path, true);
    }

    private void SeedIfMissing()
    {
        if (File.Exists(_path)) return;
        try
        {
            var seed = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "web-apps.json");
            if (File.Exists(seed))
                File.Copy(seed, _path, false);
            else
                File.WriteAllText(_path, "{\n  \"sites\": []\n}\n", new UTF8Encoding(false));
        }
        catch
        {
            // 写不进去时按空清单显示，不阻塞启动
        }
    }
}
