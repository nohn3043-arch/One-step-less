using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using OneStepLess.Models;

namespace OneStepLess.Services;

public sealed class SigninState
{
    public string Date { get; set; } = "";
    public List<string> Done { get; set; } = new();
}

/// <summary>
/// 签到清单改为外置 JSON 驱动：优先读取 %APPDATA%\one-step-less\signin-sites.json，
/// 其次读取程序目录的 Assets\signin-sites.json，都没有时回退到内置清单。
/// 改完 JSON 重开签到窗口即生效，不需要重新编译或重新安装。
/// </summary>
public sealed class SigninService
{
    private sealed class CatalogFile
    {
        [JsonPropertyName("sites")]
        public List<SigninSite> Sites { get; set; } = new();
    }

    private static readonly JsonSerializerOptions CatalogJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly IReadOnlyList<SigninSite> BuiltinSites = new List<SigninSite>
    {
        new("chatglm", "智谱清言", null, "chatglm"),
        new("doubao", "豆包", null, "doubao"),
        new("trae", "TRAE CN", null, "trae-cn"),
        new("zcode", "ZCode", null, "zcode"),
        new("astudio", "AStudio", null, "astudio"),
        new("lobsterai", "LobsterAI", null, "lobsterai"),
        new("workbuddy", "WorkBuddy", null, "workbuddy"),
        new("mobileclaw", "MobileClaw", null, "mobileclaw"),
        new("lingxi", "灵犀", null, "lingxi"),
        new("raccoon", "商汤小浣熊", null, "raccoon"),
    };

    public static readonly string Script = """
        (() => {
          const kw = /__KW__/;
          const visible = el => {
            const r = el.getBoundingClientRect();
            const s = getComputedStyle(el);
            return r.width > 1 && r.height > 1 && s.visibility !== 'hidden'
              && s.display !== 'none' && Number(s.opacity) > 0;
          };
          const text = el => (el.innerText || '').trim();
          const all = [...document.querySelectorAll('button, a, [role="button"], div, span')]
            .filter(el => visible(el) && text(el) && text(el).length <= 12 && kw.test(text(el)));
          // 只保留最内层元素，避免同时点到外层容器
          const els = all.filter(el => !all.some(other => other !== el && other.contains(el)));
          if (!els.length) return { ok: false, msg: '未找到签到入口(可能未登录,或该站无网页签到)' };
          els[0].click();
          return { ok: true, msg: '已点击「' + text(els[0]) + '」,请在原网站核验结果' };
        })()
        """;

    private readonly string _path;
    private readonly string _catalogPath;
    private readonly object _gate = new();
    private IReadOnlyList<SigninSite>? _cached;
    private DateTime _cachedWriteTime = DateTime.MinValue;
    private long _cachedLength = -1;

    /// <summary>默认关键词：多数签到按钮带这三个词之一。</summary>
    public const string DefaultKeywords = "签到,领取,打卡";

    /// <summary>
    /// 按站点自定义的关键词生成签到脚本。关键词支持逗号、顿号、分号、空格分隔
    /// （如「每日登录, 领积分」）。为空时回退默认「签到,领取,打卡」。
    /// </summary>
    public static string BuildScript(string? keywords)
    {
        var kws = (keywords ?? "")
            .Split(new[] { ',', '，', '、', ';', '；', ' ', '\t', '\n', '\r' },
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct()
            .ToArray();
        if (kws.Length == 0)
            kws = DefaultKeywords.Split(',', StringSplitOptions.RemoveEmptyEntries);
        var pattern = string.Join("|", kws.Select(System.Text.RegularExpressions.Regex.Escape));
        return Script.Replace("__KW__", pattern);
    }

    public SigninService(string path, string catalogPath)
    {
        _path = path;
        _catalogPath = catalogPath;
        SeedCatalog();
    }

    /// <summary>当前生效的清单文件路径，供界面提示与外部编辑。</summary>
    public string CatalogPath => _catalogPath;

    /// <summary>按需读取清单；文件被外部改动后（按修改时间与长度判断）自动重载。</summary>
    public IReadOnlyList<SigninSite> Sites
    {
        get
        {
            lock (_gate)
            {
                return LoadCatalog();
            }
        }
    }

    private IReadOnlyList<SigninSite> LoadCatalog()
    {
        var path = ResolvePath();
        if (path == null) return _cached ??= BuiltinSites;

        try
        {
            var info = new FileInfo(path);
            if (_cached != null
                && info.LastWriteTimeUtc == _cachedWriteTime
                && info.Length == _cachedLength)
            {
                return _cached;
            }

            var json = File.ReadAllText(path, Encoding.UTF8);
            var parsed = JsonSerializer.Deserialize<CatalogFile>(json, CatalogJsonOptions);

            _cachedWriteTime = info.LastWriteTimeUtc;
            _cachedLength = info.Length;

            if (parsed?.Sites == null) return _cached ??= BuiltinSites;

            var sites = parsed.Sites
                .Where(site => !string.IsNullOrWhiteSpace(site.Id) && !string.IsNullOrWhiteSpace(site.Name))
                .Where(site => site.Enabled)
                .ToList();

            return _cached = sites;
        }
        catch
        {
            return _cached ??= BuiltinSites;
        }
    }

    private string? ResolvePath()
    {
        try
        {
            if (File.Exists(_catalogPath)) return _catalogPath;
        }
        catch
        {
            // 路径异常时继续尝试程序目录
        }

        try
        {
            var asset = Path.Combine(AppContext.BaseDirectory, "Assets", "signin-sites.json");
            if (File.Exists(asset)) return asset;
        }
        catch
        {
            // 回退到内置清单
        }

        return null;
    }

    /// <summary>首次运行时把默认清单落到用户目录，方便直接编辑。</summary>
    private void SeedCatalog()
    {
        try
        {
            if (File.Exists(_catalogPath)) return;

            var asset = Path.Combine(AppContext.BaseDirectory, "Assets", "signin-sites.json");
            if (File.Exists(asset))
            {
                File.Copy(asset, _catalogPath, false);
                return;
            }

            var seed = new CatalogFile { Sites = BuiltinSites.ToList() };
            var json = JsonSerializer.Serialize(seed, CatalogJsonOptions);
            File.WriteAllText(_catalogPath, json, new UTF8Encoding(false));
        }
        catch
        {
            // 清单写不进去时用内置清单照常显示
        }
    }

    /// <summary>把已有应用加入签到清单（写入用户目录的 signin-sites.json）。</summary>
    public bool AddSite(string appId, string name)
    {
        if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(name)) return false;

        try
        {
            var sites = ReadRawSites();
            if (sites.Any(site => string.Equals(site.Id, appId, StringComparison.OrdinalIgnoreCase)))
                return false;

            sites.Add(new SigninSite
            {
                Id = appId,
                Name = name,
                AppId = appId,
                Enabled = true,
            });

            SaveCatalog(sites);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>把某条从清单里移除（保留在应用列表里）。</summary>
    public bool RemoveSite(string id)
    {
        try
        {
            var sites = ReadRawSites();
            var removed = sites.RemoveAll(site => string.Equals(site.Id, id, StringComparison.OrdinalIgnoreCase));
            if (removed == 0) return false;

            SaveCatalog(sites);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private List<SigninSite> ReadRawSites()
    {
        var path = ResolvePath();
        if (path == null) return BuiltinSites.ToList();

        try
        {
            var json = File.ReadAllText(path, Encoding.UTF8);
            var parsed = JsonSerializer.Deserialize<CatalogFile>(json, CatalogJsonOptions);
            return parsed?.Sites ?? BuiltinSites.ToList();
        }
        catch
        {
            return BuiltinSites.ToList();
        }
    }

    private void SaveCatalog(List<SigninSite> sites)
    {
        var json = JsonSerializer.Serialize(new CatalogFile { Sites = sites }, CatalogJsonOptions);
        var temp = _catalogPath + ".tmp";
        File.WriteAllText(temp, json, new UTF8Encoding(false));
        File.Move(temp, _catalogPath, true);

        lock (_gate)
        {
            _cached = null;
            _cachedLength = -1;
            _cachedWriteTime = DateTime.MinValue;
        }
    }

    public HashSet<string> LoadToday()
    {
        try
        {
            if (!File.Exists(_path)) return new HashSet<string>();
            var json = File.ReadAllText(_path, Encoding.UTF8);
            var state = JsonSerializer.Deserialize<SigninState>(json);
            if (state == null || state.Date != DateTime.Now.ToString("yyyy-MM-dd"))
                return new HashSet<string>();
            return new HashSet<string>(state.Done ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return new HashSet<string>();
        }
    }

    public void MarkDone(string id) => SetDone(id, true);

    public void SetDone(string id, bool done)
    {
        try
        {
            var items = LoadToday();
            if (done) items.Add(id);
            else items.Remove(id);

            var state = new SigninState
            {
                Date = DateTime.Now.ToString("yyyy-MM-dd"),
                Done = items.ToList(),
            };
            var json = JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true });
            var temp = _path + ".tmp";
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            File.Move(temp, _path, true);
        }
        catch
        {
            // 签到状态写不进去不影响本次结果
        }
    }
}
